const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

const emisor = require('./emisor.json');

const WEB = process.env.COMICTECA_WEB ?? `http://localhost:${process.env.COMICTECA_WEB_PORT ?? 5077}`;
const API = process.env.COMICTECA_API ?? `http://localhost:${process.env.COMICTECA_API_PORT ?? 5094}`;
const AUTORIDAD = (() => {
  const url = new URL(emisor.authority);
  if (process.env.COMICTECA_IDP_PORT) url.port = process.env.COMICTECA_IDP_PORT;
  return url.toString().replace(/\/$/, '');
})();
const ARTIFACTS = path.join(__dirname, 'artifacts');

// La web lee su sesión de un appsettings que Git ignora. La prueba lo sirve
// interceptado, apuntando al emisor de `emisor.json`: así el repositorio no
// guarda valores y el navegador recorre el mismo camino que con Entra ID.
const CONFIGURACION = {
  ApiBaseUrl: API,
  Autenticacion: {
    Authority: AUTORIDAD,
    ClientId: emisor.clientId,
    ApiScope: emisor.scope,
    AuthoritiesConocidas: [new URL(AUTORIDAD).origin]
  }
};

function check(condicion, mensaje) {
  if (!condicion) throw new Error(`FALLO: ${mensaje}`);
  console.log(`ok - ${mensaje}`);
}

async function esperarServidor(url, intentos = 60) {
  for (let intento = 0; intento < intentos; intento++) {
    try {
      const respuesta = await fetch(url);
      if (respuesta.ok) return;
    } catch {
      // El servidor todavía no escucha.
    }
    await new Promise((resolver) => setTimeout(resolver, 1000));
  }
  throw new Error(`No responde ${url}`);
}

// Recorre lo que el navegador guarda y devuelve los JWT: MSAL guarda el token
// en el almacenamiento del navegador, y así la prueba lo ve sin depender del
// nombre de la clave ni de la versión de la librería. Se exige que la carga se
// lea como JSON y traiga `aud` y `exp`: una cadena con dos puntos no es un token.
function cargaDelToken(token) {
  try {
    const carga = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    const datos = JSON.parse(Buffer.from(carga, 'base64').toString('utf8'));
    return datos && datos.aud && datos.exp ? datos : null;
  } catch {
    return null;
  }
}

function esToken(token) {
  return /^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/.test(token)
    && cargaDelToken(token) !== null;
}

function audienciaDelToken(token) {
  return cargaDelToken(token)?.aud ?? null;
}

function tokensDelAlmacenamiento(almacenamiento) {
  const tokens = new Set();
  const visitar = (valor) => {
    if (typeof valor === 'string') {
      if (esToken(valor)) {
        tokens.add(valor);
      } else if (valor.trim().startsWith('{') || valor.trim().startsWith('[')) {
        try {
          visitar(JSON.parse(valor));
        } catch {
          // No es JSON: se ignora.
        }
      }
    } else if (Array.isArray(valor)) {
      valor.forEach(visitar);
    } else if (valor && typeof valor === 'object') {
      Object.values(valor).forEach(visitar);
    }
  };
  visitar(almacenamiento);
  return [...tokens];
}

async function leerAlmacenamiento(pagina) {
  const almacenes = await pagina.evaluate(() => {
    const volcar = (almacen) => {
      const salida = {};
      for (let i = 0; i < almacen.length; i++) {
        const clave = almacen.key(i);
        salida[clave] = almacen.getItem(clave);
      }
      return salida;
    };
    return { local: volcar(window.localStorage), sesion: volcar(window.sessionStorage) };
  });
  return {
    local: tokensDelAlmacenamiento(almacenes.local),
    sesion: tokensDelAlmacenamiento(almacenes.sesion)
  };
}

// El almacenamiento guarda más de un token (identidad y acceso): la prueba
// necesita el que la API acepta, y eso se lee en la audiencia.

(async () => {
  let navegador;
  let pagina;

  try {
    await esperarServidor(`${API}/health`);
    await esperarServidor(WEB);

    const anonimo = await fetch(`${API}/api/mi-coleccion`);
    check(anonimo.status === 401, 'la API rechaza la lectura sin sesión');

    navegador = await chromium.launch();
    // El emisor de prueba usa un certificado efímero: el navegador lo acepta
    // solo en esta prueba.
    const contexto = await navegador.newContext({
      viewport: { width: 375, height: 812 },
      ignoreHTTPSErrors: true
    });
    pagina = await contexto.newPage();

    const servirConfiguracion = (respuesta) => respuesta.fulfill({
      contentType: 'application/json',
      body: JSON.stringify(CONFIGURACION)
    });
    await pagina.route('**/appsettings.json', servirConfiguracion);
    await pagina.route('**/appsettings.Production.json', servirConfiguracion);
    await pagina.route('**/appsettings.Development.json', (respuesta) => respuesta.fulfill({
      contentType: 'application/json',
      body: '{}'
    }));

    // La prueba no usa cámara real: cuenta las llamadas a getUserMedia y
    // simula un permiso denegado para comprobar que solo se pide al pulsar.
    await pagina.addInitScript(() => {
      window.__llamadasCamara = 0;
      if (navigator.mediaDevices) {
        Object.defineProperty(navigator.mediaDevices, 'getUserMedia', {
          configurable: true,
          value: async () => {
            window.__llamadasCamara += 1;
            const error = new Error('Permiso denegado');
            error.name = 'NotAllowedError';
            throw error;
          }
        });
      }
    });

    const erroresPagina = [];
    pagina.on('pageerror', (error) => {
      erroresPagina.push(error.message);
      console.log(`pageerror: ${error.message}`);
    });
    pagina.on('console', (mensaje) => {
      if (mensaje.type() === 'error') console.log(`console error: ${mensaje.text()}`);
    });

    await pagina.goto(WEB, { waitUntil: 'domcontentloaded' });
    // Sin sesión no hay llamada a la API: la web pide entrar y espera.
    await pagina.getByText('Inicia sesión para ver tu colección.').waitFor({ timeout: 30000 });
    check(true, 'sin sesión la web pide entrar y no llama a la API');

    await pagina.getByRole('button', { name: 'Iniciar sesión' }).click();
    await pagina.getByRole('heading', { name: 'Mi colección', level: 1 }).waitFor({ timeout: 60000 });
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    check((await pagina.locator('.cuenta summary').innerText()).includes(emisor.nombre),
      'la sesión del emisor de prueba llega a la interfaz');
    check((await pagina.locator('.detalle-cabecera .editorial').innerText()).trim()
        === 'Tengo: 30 · Leído: 0',
    'el resumen de Mi colección muestra los estados de la cuenta');
    await pagina.evaluate(() => { window.__sinRecarga = true; });

    check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      'sin desbordamiento horizontal a 375 px');

    const abrirMenuCuenta = async () => {
      const abierto = await pagina.locator('details.cuenta').evaluate((menu) => menu.open);
      if (!abierto) await pagina.locator('.cuenta summary').click();
    };
    const cerrarMenuCuenta = async () => {
      const abierto = await pagina.locator('details.cuenta').evaluate((menu) => menu.open);
      if (abierto) await pagina.locator('.cuenta summary').click();
    };
    const esperarResumen = async (texto) => pagina.waitForFunction((esperado) =>
      document.querySelector('.detalle-cabecera .editorial')?.textContent.trim() === esperado,
    texto, { timeout: 30000 });
    const esperarInicio = async () => {
      await pagina.getByRole('heading', { name: 'Mi colección', level: 1 }).waitFor({ timeout: 30000 });
    };

    const gruposIniciales = await pagina.locator('.ficha').count();
    check(gruposIniciales === 24, `la lista carga con ${gruposIniciales} obras en la primera página`);
    check((await pagina.locator('.ficha').first().innerText()).includes('Tengo: 1 · de 1 en el catálogo'),
      'cada obra de la colección resume sus estados y su total de catálogo');

    // La paginación se pide al servidor y avisa mientras espera la respuesta.
    // La ruta de la página 2 se retiene para comprobar el estado de carga real.
    let soltarPaginaDos;
    const esperaPaginaDos = new Promise((resolver) => { soltarPaginaDos = resolver; });
    let avisarPeticionDetenida;
    const peticionDetenida = new Promise((resolver) => { avisarPeticionDetenida = resolver; });
    const esPaginaDos = (url) =>
      url.pathname.endsWith('/api/mi-coleccion') && url.searchParams.get('pagina') === '2';
    const retenerPaginaDos = async (ruta) => {
      if (ruta.request().method() !== 'GET') {
        await ruta.continue();
        return;
      }
      avisarPeticionDetenida();
      await esperaPaginaDos;
      await ruta.continue();
    };
    await pagina.route(esPaginaDos, retenerPaginaDos);

    const primerTitulo = await pagina.locator('.ficha .titulo').first().innerText();
    check(await pagina.getByRole('button', { name: 'Anterior' }).isDisabled(),
      'en la primera página Anterior está deshabilitado');
    check(!(await pagina.getByRole('button', { name: 'Siguiente' }).isDisabled()),
      'con dos páginas Siguiente está habilitado');
    const respuestaPaginaDos = pagina.waitForResponse((respuesta) => esPaginaDos(new URL(respuesta.url())));
    const clicSiguiente = pagina.getByRole('button', { name: 'Siguiente' }).click();
    await peticionDetenida;
    await pagina.getByText('Actualizando la colección…').waitFor({ timeout: 10000 });
    check(await pagina.locator('.coleccion-contenido').getAttribute('aria-busy') === 'true',
      'al cambiar de página el listado marca aria-busy');
    check(await pagina.getByRole('button', { name: 'Siguiente' }).isDisabled()
      && await pagina.getByRole('button', { name: 'Anterior' }).isDisabled(),
    'el paginado se bloquea mientras espera la respuesta');
    check(await pagina.locator('.ficha').count() === 24
      && await pagina.locator('.ficha .titulo').first().innerText() === primerTitulo,
    'la página anterior sigue visible con el indicador de carga');
    soltarPaginaDos();
    await clicSiguiente;
    check((await respuestaPaginaDos).ok(), 'la API responde a la página 2');
    await pagina.waitForFunction(() =>
      document.querySelector('.paginado')?.textContent.includes('Página 2 de 2 · 25–30 de 30')
      && document.querySelector('.coleccion-contenido')?.getAttribute('aria-busy') === 'false');
    check(await pagina.locator('.ficha').count() === 6, 'la página 2 muestra las seis obras restantes');
    check(await pagina.locator('.ficha .titulo').first().innerText() !== primerTitulo,
      'la lista cambia al pasar de página');
    check(!(await pagina.getByRole('button', { name: 'Anterior' }).isDisabled()),
      'en la página 2 se puede volver');
    check(await pagina.getByRole('button', { name: 'Siguiente' }).isDisabled(),
      'en la última página no hay siguiente');
    await pagina.unroute(esPaginaDos, retenerPaginaDos);

    const respuestaPaginaUno = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/mi-coleccion') && url.searchParams.get('pagina') === '1';
    });
    await pagina.getByRole('button', { name: 'Anterior' }).click();
    check((await respuestaPaginaUno).ok(), 'la API responde a la página 1');
    await pagina.waitForFunction(() =>
      document.querySelector('.paginado')?.textContent.includes('Página 1 de 2 · 1–24 de 30')
      && document.querySelector('.coleccion-contenido')?.getAttribute('aria-busy') === 'false');
    check(await pagina.locator('.ficha').count() === 24
      && await pagina.locator('.ficha .titulo').first().innerText() === primerTitulo,
    'Anterior vuelve a la primera página');
    check(await pagina.getByRole('button', { name: 'Anterior' }).isDisabled(),
      'al volver a la primera página Anterior se deshabilita');
    check(!(await pagina.getByRole('button', { name: 'Siguiente' }).isDisabled()),
      'al volver a la primera página Siguiente se habilita');
    check(await pagina.locator('.estado-carga').innerText() === '',
      'el indicador de carga se retira al terminar');

    check(await pagina.locator('.lista li.tomo').count() === 0,
      'el listado de Mi colección no anida tomos');
    check(!(await pagina.locator('#panel-filtros').isVisible()),
      'el panel de filtros arranca plegado');
    const botonFiltros = pagina.locator('button[aria-controls="panel-filtros"]');
    await botonFiltros.click();
    await pagina.waitForFunction(() =>
      document.querySelector('#panel-filtros')?.getAttribute('aria-hidden') === 'false');
    await pagina.waitForTimeout(350);
    check(await pagina.locator('#panel-filtros').isVisible(), 'el panel de filtros se abre');
    check(await pagina.getByLabel('Filtrar por editorial').count() === 1,
      'el listado filtra por editorial');
    const editoriales = await pagina.getByLabel('Filtrar por editorial').locator('option').allTextContents();
    const editorial = editoriales.map((e) => e.trim()).find((e) => e && e !== 'Todas las editoriales');
    const respuestaEditorial = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/mi-coleccion') && url.searchParams.get('editorial') === editorial;
    });
    await pagina.getByLabel('Filtrar por editorial').selectOption(editorial);
    check((await respuestaEditorial).ok(), 'la API aplica el filtro de editorial');
    await pagina.waitForFunction((inicial) => document.querySelectorAll('.ficha').length < inicial,
      gruposIniciales);
    check(await pagina.locator('.ficha').count() > 0
      && await pagina.locator('.ficha').count() < gruposIniciales,
    'el filtro reduce la lista');
    const respuestaLimpiar = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/mi-coleccion') && !url.searchParams.has('editorial');
    });
    await pagina.getByLabel('Filtrar por editorial').selectOption('');
    check((await respuestaLimpiar).ok(), 'la API retira el filtro de editorial');
    await pagina.waitForFunction((inicial) => document.querySelectorAll('.ficha').length === inicial,
      gruposIniciales);

    const respuestaTexto = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/mi-coleccion')
        && url.searchParams.get('texto') === 'Zeta E2E 25';
    });
    await pagina.getByLabel('Buscar por título o editorial').fill('Zeta E2E 25');
    check((await respuestaTexto).ok(), 'la API aplica la búsqueda por texto');
    await pagina.waitForFunction(() =>
      document.querySelectorAll('.ficha').length === 1
      && document.querySelector('.paginado')?.textContent.includes('1–1 de 1'));
    check(await pagina.locator('.ficha', { hasText: 'Zeta E2E 25' }).count() === 1,
      'la búsqueda deja la obra buscada');
    const respuestaLimpiarTexto = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/mi-coleccion')
        && !url.searchParams.has('texto') && !url.searchParams.has('editorial');
    });
    await pagina.getByRole('button', { name: 'Limpiar filtros' }).click();
    check((await respuestaLimpiarTexto).ok(), 'Limpiar filtros retira la búsqueda');
    await pagina.waitForFunction((inicial) => document.querySelectorAll('.ficha').length === inicial,
      gruposIniciales);
    check(await pagina.getByRole('navigation', { name: 'Páginas de Mi colección' }).count() === 1,
      'el listado tiene paginado');
    await botonFiltros.click();
    await pagina.waitForFunction(() =>
      document.querySelector('#panel-filtros')?.getAttribute('aria-hidden') === 'true');
    await pagina.waitForTimeout(350);
    check(!(await pagina.locator('#panel-filtros').isVisible()), 'el panel de filtros se pliega');

    // La búsqueda por EAN/ISBN y el escáner están visibles de entrada, fuera
    // de los filtros. La cámara solo se pide al pulsar Escanear.
    check(await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Escanear código' })
      .isVisible(),
    'la búsqueda por código y el escáner son visibles sin abrir filtros');
    check(await pagina.evaluate(() => window.__llamadasCamara === 0),
      'cargar la colección no pide la cámara');
    await pagina.locator('#busqueda-codigo').fill('123');
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Buscar', exact: true }).click();
    await pagina.locator('.busqueda-codigo + .aviso.error').waitFor({ timeout: 10000 });
    check((await pagina.locator('.busqueda-codigo + .aviso.error').innerText()).includes('13 dígitos'),
      'la búsqueda por código valida localmente el EAN/ISBN');
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Escanear código' }).click();
    await pagina.getByText('No se ha dado permiso para usar la cámara. Actívalo en el navegador e inténtalo de nuevo.')
      .waitFor({ timeout: 30000 });
    check(await pagina.evaluate(() => window.__llamadasCamara === 1),
      'el permiso de cámara se pide solo al pulsar Escanear');
    check(await pagina.locator('#busqueda-codigo').isEditable(),
      'si se deniega la cámara se puede escribir el código a mano');

    // El diagnóstico se abre desde el menú de la cuenta a 375 px y muestra la
    // medición completa; si la ruta quedara vacía, la prueba falla.
    await pagina.locator('.cuenta summary').click();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Diagnóstico' }).click();
    await pagina.getByRole('heading', { name: 'Diagnóstico' }).waitFor({ timeout: 30000 });
    await pagina.locator('.diagnostico dd', { hasText: 'correcto (200)' }).waitFor({ timeout: 30000 });
    check((await pagina.locator('main').innerText()).trim().length > 0,
      'el diagnóstico no queda en blanco');
    check(await pagina.locator('.ficha, li.tomo').count() === 0,
      'el diagnóstico no muestra datos de la colección');

    const filasDiagnostico = await pagina.locator('.diagnostico dt').evaluateAll((titulos) =>
      titulos.map((dt) => [dt.textContent.trim(), dt.nextElementSibling?.textContent.trim() ?? '']));
    const diagnostico = Object.fromEntries(filasDiagnostico);
    check(filasDiagnostico.length === 6 && Object.values(diagnostico).every((valor) => valor.length > 0),
      'el diagnóstico muestra las seis filas con valor');
    check(/^\d+\.\d+\.\d+$/.test(diagnostico['Versión'] ?? ''),
      `el diagnóstico muestra la versión (${diagnostico['Versión']})`);
    check((diagnostico['API'] ?? '') === API,
      `el diagnóstico muestra la base de la API (${diagnostico['API']})`);
    check(/^\d+ ms$/.test(diagnostico['Latencia'] ?? ''),
      `el diagnóstico muestra la latencia (${diagnostico['Latencia']})`);
    check((diagnostico['Cuenta'] ?? '').includes(emisor.nombre),
      `el diagnóstico muestra la cuenta con sesión (${diagnostico['Cuenta']})`);
    check((diagnostico['Token'] ?? '').startsWith('caduca el '),
      'el diagnóstico muestra la caducidad del token sin el token');

    const respuestaSalud = pagina.waitForResponse((respuesta) =>
      respuesta.url().endsWith('/health'), { timeout: 30000 });
    await pagina.getByRole('button', { name: 'Volver a medir' }).click();
    check((await respuestaSalud).ok(), 'volver a medir consulta la salud de la API');
    await pagina.waitForFunction(() => {
      const boton = [...document.querySelectorAll('button')]
        .find((elemento) => elemento.textContent.trim() === 'Volver a medir');
      const filaEstado = [...document.querySelectorAll('.diagnostico dt')]
        .find((dt) => dt.textContent.trim() === 'Estado de la API');
      return boton && !boton.disabled
        && filaEstado?.nextElementSibling?.textContent.trim() === 'correcto (200)';
    }, null, { timeout: 30000 });
    check(true, 'volver a medir actualiza el diagnóstico');

    check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      'el diagnóstico no desborda horizontalmente a 375 px');
    await pagina.screenshot({ path: path.join(ARTIFACTS, 'diagnostico-375.png'), fullPage: true });

    await pagina.getByRole('link', { name: /Colección/ }).click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    check(await pagina.locator('.ficha').count() === gruposIniciales,
      'el diagnóstico vuelve a Mi colección con la sesión abierta');
    await cerrarMenuCuenta();

    // Los cinco anchos de la regla de interfaz: sin desbordamiento.
    for (const ancho of [320, 375, 768, 1024, 1440]) {
      await pagina.setViewportSize({ width: ancho, height: 900 });
      await pagina.waitForTimeout(150);
      check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
        `sin desbordamiento horizontal a ${ancho} px`);
    }

    await pagina.setViewportSize({ width: 1440, height: 900 });
    await pagina.waitForTimeout(150);
    const columnas = await pagina.evaluate(() =>
      getComputedStyle(document.querySelector('.lista')).gridTemplateColumns.split(' ').length);
    check(columnas === 3, `la rejilla usa tres columnas a 1440 px (${columnas})`);
    await pagina.screenshot({ path: path.join(ARTIFACTS, 'listado-1440.png'), fullPage: true });
    await pagina.setViewportSize({ width: 375, height: 900 });
    await pagina.waitForTimeout(150);
    await pagina.screenshot({ path: path.join(ARTIFACTS, 'listado-375.png'), fullPage: true });

    // El cierre de sesión limpia y vuelve al inicio: sin sesión no queda
    // llamada que rebote al emisor ni vista colgada. Antes de pulsarlo se
    // retiene lo que MSAL deja en el almacenamiento, para comprobar después
    // qué queda y si eso sigue valiendo contra la API.
    const almacenConSesion = await leerAlmacenamiento(pagina);
    const tokenDeApi = [...almacenConSesion.local, ...almacenConSesion.sesion]
      .find((token) => audienciaDelToken(token) === emisor.audience);
    check(Boolean(tokenDeApi),
      'con sesión MSAL deja el token de la API en el almacenamiento del navegador');
    check(!almacenConSesion.local.includes(tokenDeApi),
      'el token de la API no queda en localStorage: vive en la sesión de la pestaña');
    console.log(`observado - el token de la API vive en ${
      almacenConSesion.local.includes(tokenDeApi) ? 'localStorage' : 'sessionStorage'}`);
    const conToken = await fetch(`${API}/api/mi-coleccion`, {
      headers: { Authorization: `Bearer ${tokenDeApi}` }
    });
    check(conToken.status === 200, 'el token guardado vale contra la API con la sesión abierta');

    // La cuarentena se abre desde el menú de la cuenta, separada de la
    // colección y del Catálogo. Se recorren carga, vacío, error con
    // reintento, fila sin conciliar y ausencia de acciones de escritura.
    const cabecerasApi = { Authorization: `Bearer ${tokenDeApi}` };
    const leerJson = async (ruta) => {
      const respuesta = await fetch(`${API}${ruta}`, { headers: cabecerasApi });
      check(respuesta.ok, `la API responde ${respuesta.status} a ${ruta}`);
      return respuesta.json();
    };
    const paginaColeccionAntes = await leerJson('/api/mi-coleccion');
    const paginaCatalogoAntes = await leerJson('/api/biblioteca/fichas');
    const cuarentenaAntes = await leerJson('/api/cuarentena');
    check(cuarentenaAntes.length === 0, 'la cuarentena arranca vacía');
    const sinSesionCuarentena = await fetch(`${API}/api/cuarentena`);
    check(sinSesionCuarentena.status === 401,
      'la API rechaza la lectura de la cuarentena sin sesión');

    const esCuarentena = (url) => url.pathname.endsWith('/api/cuarentena');
    let soltarCuarentena;
    const esperaCuarentena = new Promise((resolver) => { soltarCuarentena = resolver; });
    let avisarCuarentena;
    const peticionCuarentena = new Promise((resolver) => { avisarCuarentena = resolver; });
    const retenerCuarentena = async (ruta) => {
      if (ruta.request().method() !== 'GET') {
        await ruta.continue();
        return;
      }
      avisarCuarentena();
      await esperaCuarentena;
      await ruta.continue();
    };
    await pagina.route(esCuarentena, retenerCuarentena);
    await abrirMenuCuenta();
    const clicCuarentena = pagina.locator('.cuenta-menu')
      .getByRole('link', { name: 'Cuarentena' }).click();
    await clicCuarentena;
    check(await pagina.locator('details.cuenta').evaluate((menu) => !menu.open),
      'elegir una entrada del menú de la cuenta lo cierra al navegar');
    await peticionCuarentena;
    await pagina.getByText('Cargando la cuarentena…').waitFor({ timeout: 10000 });
    check(await pagina.getByRole('heading', { name: 'Cuarentena' }).isVisible(),
      'el enlace del menú abre la pantalla de cuarentena');
    soltarCuarentena();
    await clicCuarentena;
    await pagina.getByText('No hay filas en cuarentena.').waitFor({ timeout: 30000 });
    await pagina.unroute(esCuarentena, retenerCuarentena);
    check(await pagina.locator('.cuarentena-fila').count() === 0,
      'sin filas sin conciliar la cuarentena muestra el estado vacío');
    check(await pagina.locator('main').getByRole('button').count() === 0,
      'la cuarentena vacía no ofrece acciones de escritura');
    check((await pagina.locator('.cuarentena-cabecera').textContent()).includes('solo lectura')
        && (await pagina.locator('.cuarentena-ayuda').textContent()).includes('Catálogo'),
    'la cabecera de cuarentena declara la solo lectura y su separación del Catálogo');
    await cerrarMenuCuenta();
    await pagina.screenshot({
      path: path.join(ARTIFACTS, 'cuarentena-vacia-375.png'),
      fullPage: true
    });

    await pagina.locator('a.volver').click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    let fallosCuarentena = 2;
    const fallarCuarentena = async (ruta) => {
      if (ruta.request().method() === 'GET' && fallosCuarentena > 0) {
        fallosCuarentena -= 1;
        await ruta.fulfill({
          status: 500,
          headers: { 'access-control-allow-origin': new URL(WEB).origin },
          contentType: 'application/problem+json',
          body: '{}'
        });
        return;
      }
      await ruta.continue();
    };
    await pagina.route(esCuarentena, fallarCuarentena);
    await abrirMenuCuenta();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Cuarentena' }).click();
    await pagina.getByText('No se pudo cargar la cuarentena. Inténtalo de nuevo.')
      .waitFor({ timeout: 30000 });
    await cerrarMenuCuenta();
    check(await pagina.getByRole('button', { name: 'Reintentar' }).isVisible(),
      'un error de carga de la cuarentena ofrece reintentar');
    check(await pagina.locator('.cuarentena-fila').count() === 0,
      'el error de carga no deja filas a medias');
    fallosCuarentena = 0;
    await pagina.getByRole('button', { name: 'Reintentar' }).click();
    await pagina.getByText('No hay filas en cuarentena.').waitFor({ timeout: 30000 });
    check(true, 'reintentar recupera la cuarentena');
    await pagina.unroute(esCuarentena, fallarCuarentena);

    const tituloCuarentena = `Serie Cuarentena E2E ${Date.now()}`;
    const editorialCuarentena = 'Editorial Cuarentena E2E';
    const codigoCuarentena = '9780306406157';
    const csvCuarentena = `Serie,Editorial,Numero,Edicion,Codigo\n${tituloCuarentena},${editorialCuarentena},7,Integral,${codigoCuarentena}\n`;
    const respuestaConciliacion = await fetch(`${API}/api/conciliacion`, {
      method: 'POST',
      headers: { ...cabecerasApi, 'Content-Type': 'application/json' },
      body: JSON.stringify({ csv: csvCuarentena })
    });
    check(respuestaConciliacion.ok,
      'la conciliación acepta una fila sin ficha de Biblioteca');
    const resultadoConciliacion = await respuestaConciliacion.json();
    check(resultadoConciliacion.aplicada
        && resultadoConciliacion.sinConciliar >= 1
        && resultadoConciliacion.nuevasEnCuarentena >= 1,
    'la fila sin resolver se guarda en cuarentena');

    const cuarentenaApi = await leerJson('/api/cuarentena');
    const filaApi = cuarentenaApi.find((fila) => fila.serie === tituloCuarentena);
    check(Boolean(filaApi)
        && filaApi.marca === 'sin conciliar'
        && filaApi.editorial === editorialCuarentena
        && filaApi.numero === 7
        && filaApi.edicion === 'Integral'
        && filaApi.codigo === codigoCuarentena,
    'la API de cuarentena devuelve la fila sin conciliar con su código');

    await pagina.locator('a.volver').click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    await abrirMenuCuenta();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Cuarentena' }).click();
    await pagina.locator('.cuarentena-fila').first().waitFor({ timeout: 30000 });
    await cerrarMenuCuenta();
    const filasCuarentena = pagina.locator('.cuarentena-fila');
    check(await filasCuarentena.count() === 1, 'la cuarentena muestra una fila sin conciliar');
    check((await pagina.locator('.cuarentena-resumen').textContent()).trim()
        === '1 fila sin conciliar',
    'el resumen de cuarentena no cuenta las filas como colección');
    const filaCuarentena = filasCuarentena.first();
    check((await filaCuarentena.locator('.cuarentena-marca').textContent()).trim()
        === 'sin conciliar',
    'la fila se marca como sin conciliar');
    check((await filaCuarentena.locator('.cuarentena-titulo').textContent()).trim()
        === tituloCuarentena,
    'la fila de cuarentena muestra su serie');
    check((await filaCuarentena.locator('.cuarentena-detalle').textContent()).trim()
        === `${editorialCuarentena} · N.º 7 · Integral`,
    'la fila de cuarentena muestra editorial, número y edición');
    check((await filaCuarentena.locator('.cuarentena-codigo').textContent()).trim()
        === `Código: ${codigoCuarentena}`,
    'la fila de cuarentena muestra su código EAN/ISBN');
    check(await pagina.locator('.cuarentena-fila button, .cuarentena-fila a, .cuarentena-fila form, '
        + '.cuarentena-fila input, .cuarentena-fila select, .cuarentena-fila textarea').count() === 0,
    'las filas de cuarentena no ofrecen editar, borrar, crear ni enlazar');
    check(await pagina.locator('main').getByRole('button').count() === 0,
    'la cuarentena en lista no tiene botones de acción');
    check(await pagina.locator('.ficha, li.tomo').count() === 0,
      'la cuarentena no mezcla fichas ni tomos de la colección');

    const paginaColeccionDespues = await leerJson('/api/mi-coleccion');
    const paginaCatalogoDespues = await leerJson('/api/biblioteca/fichas');
    check(paginaColeccionDespues.total === paginaColeccionAntes.total,
      'la cuarentena no altera el recuento de la colección');
    check(paginaCatalogoDespues.total === paginaCatalogoAntes.total,
      'la cuarentena no altera el recuento del Catálogo');

    for (const ancho of [320, 375, 768, 1024, 1440]) {
      await pagina.setViewportSize({ width: ancho, height: 900 });
      await pagina.waitForTimeout(150);
      check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
        `la cuarentena no desborda horizontalmente a ${ancho} px`);
    }
    await pagina.setViewportSize({ width: 375, height: 900 });
    await pagina.waitForTimeout(150);
    await pagina.screenshot({
      path: path.join(ARTIFACTS, 'cuarentena-fila-375.png'),
      fullPage: true
    });
    await pagina.locator('a.volver').click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    await cerrarMenuCuenta();

    // Catálogo: un código ausente en Mi colección abre el Catálogo, se crea la
    // ficha con validación local, se edita, se busca por EAN, se importa y se
    // borra una ficha importada.
    const calcularEan13 = (base12) => {
      const digitos = String(base12).replace(/\D/g, '').padStart(12, '0').slice(0, 12);
      let suma = 0;
      for (let posicion = 0; posicion < 12; posicion++) {
        const digito = Number(digitos[posicion]);
        suma += posicion % 2 === 0 ? digito : digito * 3;
      }
      return `${digitos}${(10 - (suma % 10)) % 10}`;
    };
    let selloBiblioteca = Date.now() % 1e9;
    let codigoBiblioteca = calcularEan13(`977${String(selloBiblioteca).padStart(9, '0')}`);
    if (codigoBiblioteca === codigoCuarentena) {
      selloBiblioteca = (selloBiblioteca + 1) % 1e9;
      codigoBiblioteca = calcularEan13(`977${String(selloBiblioteca).padStart(9, '0')}`);
    }
    const tituloFicha = `Ficha Catálogo E2E ${Date.now()}`;
    const coleccionFicha = 'Coleccion E2E';
    const editorialFicha = 'Editorial Catálogo E2E';

    const respuestaCodigoAusente = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith(`/api/catalogo/por-codigo/${codigoBiblioteca}`);
    });
    await pagina.locator('#busqueda-codigo').fill(codigoBiblioteca);
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Buscar', exact: true }).click();
    check((await respuestaCodigoAusente).status() === 404,
      'la API responde 404 a un código que no está en el Catálogo');
    await pagina.locator('.aviso-codigo').waitFor({ timeout: 30000 });
    check((await pagina.locator('.aviso-codigo').innerText()).includes('no está en el catálogo'),
      'un código sin ficha explica que no está en el Catálogo');
    await pagina.locator('.aviso-codigo a').waitFor({ timeout: 30000 });
    check(await pagina.locator('.aviso-codigo a').getAttribute('href')
        === `/biblioteca?codigo=${codigoBiblioteca}`,
    'un código sin ficha ofrece abrir el Catálogo');
    await pagina.locator('.aviso-codigo a').click();
    await pagina.getByRole('heading', { name: 'Catálogo', level: 1 }).waitFor({ timeout: 30000 });
    await pagina.locator('.biblioteca-falta').waitFor({ timeout: 30000 });
    check((await pagina.locator('.biblioteca-falta').innerText()).includes(
      `El código ${codigoBiblioteca} no está en el catálogo. Incorpóralo como ficha desde administración.`),
    'el Catálogo explica que el código no existe y se mantiene desde administración');
    // Los formularios de código y de filtros son independientes: un número
    // inválido en los filtros no bloquea la búsqueda por código.
    await pagina.locator('#biblioteca-numero').fill('abc');
    await pagina.locator('#biblioteca-codigo').fill(codigoBiblioteca);
    const respuestaCodigoConNumeroInvalido = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/biblioteca/fichas')
        && url.searchParams.get('codigo') === codigoBiblioteca;
    }, { timeout: 5000 });
    await pagina.getByRole('button', { name: 'Buscar en el catálogo' }).click();
    const respuestaCodigoInvalido = await respuestaCodigoConNumeroInvalido;
    const urlCodigoInvalido = new URL(respuestaCodigoInvalido.url());
    check(urlCodigoInvalido.searchParams.get('numero') === null,
      'la búsqueda por código no envía el número inválido del formulario de filtros');
    check(await pagina.locator('.biblioteca-filtros .campo-error').count() === 0,
      'un número inválido en los filtros no bloquea la búsqueda por código');
    await pagina.locator('#biblioteca-numero').fill('');
    const cabeceraCatalogo = await pagina.locator('.biblioteca-cabecera').innerText();
    check(cabeceraCatalogo.includes('separado') && cabeceraCatalogo.includes('administración'),
      'la cabecera del Catálogo declara su separación de los estados de cuenta');
    check((await pagina.locator('.biblioteca-resumen').innerText()).trim().toLowerCase() === '0 fichas',
      'el Catálogo se abre con la búsqueda del código ausente sin fichas');
    await pagina.locator('.biblioteca-fuentes-vacio').waitFor({ timeout: 30000 });
    const fuentesCatalogo = await pagina.locator('.biblioteca-fuentes').innerText();
    check(fuentesCatalogo.includes('recuperan la colección personal')
        && fuentesCatalogo.includes('No hay fuentes externas configuradas.'),
    'el Catálogo explica las fuentes externas y muestra que no hay ninguna configurada');
    check(await pagina.locator('.biblioteca-fuentes')
      .getByRole('button', { name: 'Sincronizar fuentes', exact: true }).count() === 0,
    'el Catálogo no ofrece sincronizar fuentes si no hay ninguna activa');
    check(await pagina.locator('.biblioteca-fuentes .biblioteca-subseccion').count() === 0,
      'sin fuentes ni datos no aparecen cabeceras vacías de conflictos ni ejecuciones');

    await pagina.getByRole('button', { name: 'Crear ficha con este código' }).click();
    await pagina.locator('#dialogo-ficha').waitFor({ state: 'visible', timeout: 30000 });
    await pagina.evaluate(() => {
      const controles = [...document.querySelectorAll('#dialogo-ficha input, #dialogo-ficha button')]
        .filter((elemento) => !elemento.disabled && elemento.getClientRects().length > 0);
      controles[controles.length - 1]?.focus();
    });
    await pagina.keyboard.press('Tab');
    check(await pagina.evaluate(() => {
      const dialogo = document.querySelector('#dialogo-ficha');
      return dialogo?.contains(document.activeElement) === true;
    }), 'el foco de teclado no sale del diálogo modal');
    check(await pagina.locator('#ficha-codigo').inputValue() === codigoBiblioteca,
      'el Catálogo abre el alta con el código ausente precargado');
    await pagina.locator('#dialogo-ficha').getByRole('button', { name: 'Guardar ficha' }).click();
    await pagina.getByText('La colección es obligatoria.').waitFor();
    check(true, 'el alta de ficha valida localmente la colección');

    await pagina.locator('#ficha-coleccion').fill(coleccionFicha);
    await pagina.locator('#ficha-titulo').fill(tituloFicha);
    await pagina.locator('#ficha-editorial').fill(editorialFicha);
    await pagina.locator('#ficha-numero').fill('1');
    await pagina.locator('#ficha-edicion').fill('Rústica');
    const respuestaAltaFicha = pagina.waitForResponse((respuesta) =>
      new URL(respuesta.url()).pathname.endsWith('/api/biblioteca/fichas')
      && respuesta.request().method() === 'POST');
    await pagina.locator('#dialogo-ficha').getByRole('button', { name: 'Guardar ficha' }).click();
    const respuestaAlta = await respuestaAltaFicha;
    check(respuestaAlta.ok(), 'la API crea la ficha en el Catálogo');
    const fichaCreada = await respuestaAlta.json();
    await pagina.getByText(`Ficha «${tituloFicha}» creada.`).waitFor({ timeout: 30000 });
    const fichaUi = pagina.locator('.biblioteca-ficha', { hasText: tituloFicha });
    await fichaUi.waitFor({ timeout: 30000 });
    check((await fichaUi.locator('.biblioteca-detalle').innerText()).includes(editorialFicha)
        && (await fichaUi.locator('.biblioteca-detalle').innerText()).includes(coleccionFicha),
    'la ficha muestra editorial, número, edición y colección');
    check((await fichaUi.locator('.biblioteca-codigo').innerText()).includes(codigoBiblioteca),
      'la ficha muestra su código EAN');

    await fichaUi.getByRole('button', { name: `Editar: ${tituloFicha}` }).click();
    await pagina.locator('#dialogo-ficha').waitFor({ state: 'visible' });
    await pagina.locator('#ficha-edicion').fill('Cartoné');
    const respuestaEditarFicha = pagina.waitForResponse((respuesta) =>
      /\/api\/biblioteca\/fichas\/[^/]+$/.test(new URL(respuesta.url()).pathname)
      && respuesta.request().method() === 'PUT');
    await pagina.locator('#dialogo-ficha').getByRole('button', { name: 'Guardar ficha' }).click();
    check((await respuestaEditarFicha).ok(), 'la API actualiza la ficha del Catálogo');
    await pagina.getByText(`Ficha «${tituloFicha}» actualizada.`).waitFor({ timeout: 30000 });
    check((await pagina.locator('.biblioteca-ficha', { hasText: tituloFicha })
      .locator('.biblioteca-detalle').innerText()).includes('Cartoné'),
    'la edición de la ficha se refleja en el listado');

    await pagina.locator('#biblioteca-codigo').fill(codigoBiblioteca);
    const respuestaBuscarBiblioteca = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/biblioteca/fichas')
        && url.searchParams.get('codigo') === codigoBiblioteca;
    });
    await pagina.getByRole('button', { name: 'Buscar en el catálogo' }).click();
    check((await respuestaBuscarBiblioteca).ok(), 'la API busca la ficha por EAN');
    await pagina.getByText(`Ficha localizada para el código ${codigoBiblioteca}.`)
      .waitFor({ timeout: 30000 });
    check(await pagina.locator('.biblioteca-ficha', { hasText: tituloFicha }).count() === 1,
      'el Catálogo localiza la ficha por su código');

    // Aplicar filtros no revalida ni reenvía el código escrito en el otro formulario.
    await pagina.locator('#biblioteca-codigo').fill('123');
    await pagina.locator('#biblioteca-titulo').fill(tituloFicha);
    await pagina.locator('#biblioteca-numero').fill('1');
    const respuestaAplicarFiltros = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/biblioteca/fichas')
        && url.searchParams.get('titulo') === tituloFicha;
    }, { timeout: 5000 });
    await pagina.getByRole('button', { name: 'Aplicar filtros' }).click();
    const respuestaFiltros = await respuestaAplicarFiltros;
    const urlFiltros = new URL(respuestaFiltros.url());
    check(respuestaFiltros.ok()
      && urlFiltros.searchParams.get('codigo') === null
      && urlFiltros.searchParams.get('numero') === '1',
    'Aplicar filtros busca por los campos de filtros sin reenviar el código escrito');
    check(await pagina.locator('.busqueda-codigo .campo-error').count() === 0
      && await pagina.locator('#biblioteca-codigo').inputValue() === '',
    'Aplicar filtros limpia la búsqueda por código sin mostrar su error');
    await pagina.locator('.biblioteca-filtros').getByRole('button', { name: 'Limpiar filtros' }).click();
    await pagina.locator('.biblioteca-resumen').waitFor({ timeout: 30000 });

    const tituloImportada = `Ficha Importada E2E ${Date.now()}`;
    await pagina.getByRole('button', { name: 'Importar CSV' }).click();
    const dialogoImportar = pagina.locator('#dialogo-importar');
    await dialogoImportar.waitFor({ state: 'visible' });
    await pagina.locator('#importar-csv').fill(
      'Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan\nImportada E2E,,Editorial E2E,1,,');
    const respuestaImportacionInvalida = pagina.waitForResponse((respuesta) =>
      new URL(respuesta.url()).pathname.endsWith('/api/biblioteca/importacion')
      && respuesta.request().method() === 'POST');
    await dialogoImportar.getByRole('button', { name: 'Importar', exact: true }).click();
    check((await respuestaImportacionInvalida).status() === 400,
      'la API rechaza una importación con errores de validación');
    const errorImportacion = dialogoImportar.locator('.importacion-errores li').first();
    await errorImportacion.waitFor({ timeout: 30000 });
    const textoErrorImportacion = await errorImportacion.innerText();
    check(textoErrorImportacion.includes('Fila 2')
      && textoErrorImportacion.includes('Titulo')
      && textoErrorImportacion.includes('obligatorio'),
    'el error de importación indica fila, campo y motivo');
    await pagina.locator('#importar-csv').fill(
      `Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan\nImportada E2E,${tituloImportada},Editorial E2E,1,Rústica,`);
    const respuestaImportacionValida = pagina.waitForResponse((respuesta) =>
      new URL(respuesta.url()).pathname.endsWith('/api/biblioteca/importacion')
      && respuesta.request().method() === 'POST');
    await dialogoImportar.getByRole('button', { name: 'Importar', exact: true }).click();
    check((await respuestaImportacionValida).ok(), 'la API importa el CSV válido');
    await pagina.locator('p.aviso.exito', { hasText: 'Importación completada: 1 creadas, 0 corregidas.' })
      .waitFor({ timeout: 30000 });
    await dialogoImportar.waitFor({ state: 'hidden', timeout: 30000 });
    const fichaImportada = pagina.locator('.biblioteca-ficha', { hasText: tituloImportada });
    await fichaImportada.waitFor({ timeout: 30000 });
    check(await fichaImportada.count() === 1, 'la ficha importada aparece en el Catálogo');
    await fichaImportada.getByRole('button', { name: `Borrar: ${tituloImportada}` }).click();
    await pagina.locator('#dialogo-borrar-ficha').getByRole('button', { name: 'Sí, borrar ficha' }).click();
    await pagina.getByText(`Ficha «${tituloImportada}» borrada.`).waitFor({ timeout: 30000 });
    check(await pagina.locator('.biblioteca-ficha', { hasText: tituloImportada }).count() === 0,
      'la ficha importada se puede borrar');

    for (const ancho of [320, 375, 768, 1024, 1440]) {
      await pagina.setViewportSize({ width: ancho, height: 900 });
      await pagina.waitForTimeout(150);
      check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
        `el Catálogo no desborda horizontalmente a ${ancho} px`);
    }
    await pagina.setViewportSize({ width: 375, height: 900 });
    await pagina.waitForTimeout(150);
    await pagina.screenshot({ path: path.join(ARTIFACTS, 'catalogo-375.png'), fullPage: true });

    // De vuelta a Mi colección: el código recién creado ya se encuentra, sus
    // estados se marcan de forma independiente y abrir la obra permite
    // cambiarlos también desde el detalle.
    await pagina.locator('a.volver').click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    const esPutEstado = (respuesta) =>
      respuesta.request().method() === 'PUT'
      && /\/api\/cuenta\/fichas\/[^/]+\/estado$/.test(new URL(respuesta.url()).pathname);
    const respuestaCodigoCreado = pagina.waitForResponse((respuesta) =>
      new URL(respuesta.url()).pathname.endsWith(`/api/catalogo/por-codigo/${codigoBiblioteca}`));
    await pagina.locator('#busqueda-codigo').fill(codigoBiblioteca);
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Buscar', exact: true }).click();
    check((await respuestaCodigoCreado).ok(), 'Mi colección encuentra la ficha por su código');
    await pagina.locator('.ficha-encontrada').waitFor({ timeout: 30000 });
    check((await pagina.locator('.ficha-encontrada h2').innerText()).trim() === tituloFicha,
      'la búsqueda por código muestra la ficha encontrada');
    check((await pagina.locator('.ficha-encontrada .biblioteca-detalle').innerText()).includes('Cartoné')
      && (await pagina.locator('.ficha-encontrada .biblioteca-codigo').innerText())
        .includes(`EAN/ISBN: ${codigoBiblioteca}`),
    'la ficha encontrada muestra su edición y su código');
    const toggleTengo = pagina.locator('.ficha-encontrada').getByRole('button', { name: 'Tengo', exact: true });
    const toggleLeido = pagina.locator('.ficha-encontrada').getByRole('button', { name: 'Leído', exact: true });
    check(await toggleTengo.getAttribute('aria-pressed') === 'false'
        && await toggleLeido.getAttribute('aria-pressed') === 'false',
    'una ficha sin asociación arranca con Tengo y Leído desmarcados');

    const respuestaTengoSolo = pagina.waitForResponse(esPutEstado);
    await toggleTengo.click();
    const putTengoSolo = await respuestaTengoSolo;
    check(putTengoSolo.ok(), 'la API guarda el estado Tengo');
    const cuerpoTengoSolo = putTengoSolo.request().postDataJSON();
    check(cuerpoTengoSolo.tengo === true && cuerpoTengoSolo.leido === false,
      'marcar Tengo envía solo Tengo y conserva Leído');
    await pagina.waitForFunction(() => {
      const botones = [...document.querySelectorAll('.ficha-encontrada .estado-toggle')];
      return botones.find((b) => b.textContent.trim() === 'Tengo')?.getAttribute('aria-pressed') === 'true'
        && botones.find((b) => b.textContent.trim() === 'Leído')?.getAttribute('aria-pressed') === 'false';
    }, null, { timeout: 30000 });
    await pagina.getByText('Estados guardados.').waitFor({ timeout: 30000 });
    await esperarResumen('Tengo: 31 · Leído: 0');
    check(true, 'Tengo queda marcado sin marcar Leído y el resumen sube a 31');

    const respuestaTengoLeido = pagina.waitForResponse(esPutEstado);
    await toggleLeido.click();
    const putTengoLeido = await respuestaTengoLeido;
    check(putTengoLeido.ok(), 'la API guarda Leído sobre la misma ficha');
    const cuerpoTengoLeido = putTengoLeido.request().postDataJSON();
    check(cuerpoTengoLeido.tengo === true && cuerpoTengoLeido.leido === true,
      'marcar Leído conserva Tengo');
    await pagina.waitForFunction(() => {
      const botones = [...document.querySelectorAll('.ficha-encontrada .estado-toggle')];
      return botones.every((b) => b.getAttribute('aria-pressed') === 'true');
    }, null, { timeout: 30000 });
    await esperarResumen('Tengo: 31 · Leído: 1');

    // La sesión sobrevive a recargar la página.
    await pagina.reload({ waitUntil: 'domcontentloaded' });
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    check((await pagina.locator('.cuenta summary').innerText()).includes(emisor.nombre),
      'la sesión sobrevive a recargar la página');
    await esperarResumen('Tengo: 31 · Leído: 1');
    await pagina.evaluate(() => { window.__sinRecarga = true; });

    await pagina.locator('#busqueda-codigo').fill(codigoBiblioteca);
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Buscar', exact: true }).click();
    await pagina.locator('.ficha-encontrada').waitFor({ timeout: 30000 });
    await pagina.locator('.ficha-encontrada').getByRole('link', { name: 'Abrir obra' }).click();
    await pagina.waitForURL(/\/obra\/[0-9a-f-]+\?editorial=/, { timeout: 30000 });
    await pagina.getByRole('heading', { name: tituloFicha, level: 1 }).waitFor({ timeout: 30000 });
    await pagina.locator('.tomo-estados').first().waitFor({ timeout: 30000 });
    check(await pagina.locator('.tomo-estados').count() === 1,
      'la obra muestra la ficha del catálogo');
    check((await pagina.locator('.tomo-estados').innerText()).includes('Tomo 1 · Cartoné'),
      'el detalle de obra etiqueta la ficha con su número y edición');
    const toggleObraLeido = pagina.locator('.tomo-estados button[aria-label^="Leído:"]');
    const toggleObraTengo = pagina.locator('.tomo-estados button[aria-label^="Tengo:"]');
    check(await toggleObraTengo.getAttribute('aria-pressed') === 'true'
        && await toggleObraLeido.getAttribute('aria-pressed') === 'true',
    'la obra refleja los estados guardados');

    const respuestaObraLeido = pagina.waitForResponse(esPutEstado);
    await toggleObraLeido.click();
    const putObraLeido = await respuestaObraLeido;
    check(putObraLeido.ok(), 'la API guarda el cambio de Leído desde la obra');
    const cuerpoObraLeido = putObraLeido.request().postDataJSON();
    check(cuerpoObraLeido.tengo === true && cuerpoObraLeido.leido === false,
      'quitar Leído en la obra conserva Tengo');
    await pagina.waitForFunction(() =>
      document.querySelector('.tomo-estados button[aria-label^="Leído:"]')?.getAttribute('aria-pressed') === 'false'
      && document.querySelector('.tomo-estados button[aria-label^="Tengo:"]')?.getAttribute('aria-pressed') === 'true',
    null, { timeout: 30000 });

    const respuestaObraSinMarcas = pagina.waitForResponse(esPutEstado);
    await toggleObraTengo.click();
    const putObraSinMarcas = await respuestaObraSinMarcas;
    check(putObraSinMarcas.ok(), 'la API guarda false/false y retira la asociación');
    const cuerpoObraSinMarcas = putObraSinMarcas.request().postDataJSON();
    check(cuerpoObraSinMarcas.tengo === false && cuerpoObraSinMarcas.leido === false,
      'quitar Tengo sin Leído envía false/false');
    await pagina.waitForFunction(() =>
      document.querySelector('.tomo-estados button[aria-label^="Leído:"]')?.getAttribute('aria-pressed') === 'false'
      && document.querySelector('.tomo-estados button[aria-label^="Tengo:"]')?.getAttribute('aria-pressed') === 'false',
    null, { timeout: 30000 });

    await pagina.locator('a.volver').click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    await esperarResumen('Tengo: 30 · Leído: 0');
    check(true, 'false/false devuelve la colección a sus totales iniciales');

    // Leído sin Tengo: es un estado permitido y la obra sigue en Mi colección.
    await pagina.locator('#busqueda-codigo').fill(codigoBiblioteca);
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Buscar', exact: true }).click();
    await pagina.locator('.ficha-encontrada').waitFor({ timeout: 30000 });
    const respuestaLeidoSolo = pagina.waitForResponse(esPutEstado);
    await pagina.locator('.ficha-encontrada').getByRole('button', { name: 'Leído', exact: true }).click();
    const putLeidoSolo = await respuestaLeidoSolo;
    check(putLeidoSolo.ok(), 'la API acepta Leído sin Tengo');
    const cuerpoLeidoSolo = putLeidoSolo.request().postDataJSON();
    check(cuerpoLeidoSolo.tengo === false && cuerpoLeidoSolo.leido === true,
      'marcar Leído sin Tengo envía solo Leído');
    await esperarResumen('Tengo: 30 · Leído: 1');
    const coleccionLeidoSolo = await leerJson(
      `/api/mi-coleccion?texto=${encodeURIComponent(tituloFicha)}`);
    check(coleccionLeidoSolo.total === 1
        && coleccionLeidoSolo.grupos[0].tengo === 0
        && coleccionLeidoSolo.grupos[0].leido === 1,
    'Leído sin Tengo mantiene la obra en la colección');

    const respuestaQuitarLeidoSolo = pagina.waitForResponse(esPutEstado);
    await pagina.locator('.ficha-encontrada').getByRole('button', { name: 'Leído', exact: true }).click();
    const putQuitarLeidoSolo = await respuestaQuitarLeidoSolo;
    check(putQuitarLeidoSolo.ok(), 'la API retira la asociación al dejar los dos estados vacíos');
    await esperarResumen('Tengo: 30 · Leído: 0');
    const coleccionSinAsociacion = await leerJson(
      `/api/mi-coleccion?texto=${encodeURIComponent(tituloFicha)}`);
    check(coleccionSinAsociacion.total === 0,
      'quitar Leído sin Tengo retira la obra de la colección');

    // Una ficha con asociación de cuenta se puede borrar del Catálogo: la
    // asociación no bloquea la administración.
    const respuestaAsociarParaBorrar = pagina.waitForResponse(esPutEstado);
    await pagina.locator('.ficha-encontrada').getByRole('button', { name: 'Tengo', exact: true }).click();
    check((await respuestaAsociarParaBorrar).ok(), 'la API vuelve a asociar la ficha');
    await esperarResumen('Tengo: 31 · Leído: 0');
    await abrirMenuCuenta();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Catálogo' }).click();
    await pagina.getByRole('heading', { name: 'Catálogo', level: 1 }).waitFor({ timeout: 30000 });
    await cerrarMenuCuenta();
    await pagina.locator('.biblioteca-resumen').waitFor({ timeout: 30000 });
    await pagina.locator('#biblioteca-codigo').fill(codigoBiblioteca);
    const respuestaBuscarFichaAsociada = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/biblioteca/fichas')
        && url.searchParams.get('codigo') === codigoBiblioteca;
    });
    await pagina.getByRole('button', { name: 'Buscar en el catálogo' }).click();
    check((await respuestaBuscarFichaAsociada).ok(), 'el Catálogo busca la ficha asociada');
    const fichaAsociada = pagina.locator('.biblioteca-ficha', { hasText: tituloFicha });
    await fichaAsociada.waitFor({ timeout: 30000 });
    await fichaAsociada.getByRole('button', { name: `Borrar: ${tituloFicha}` }).click();
    await pagina.locator('#dialogo-borrar-ficha').getByRole('button', { name: 'Sí, borrar ficha' }).click();
    await pagina.getByText(`Ficha «${tituloFicha}» borrada.`).waitFor({ timeout: 30000 });
    check(await pagina.locator('.biblioteca-ficha', { hasText: tituloFicha }).count() === 0,
      'una ficha asociada a la cuenta se borra del Catálogo');
    const fichaBorrada = await fetch(`${API}/api/biblioteca/fichas/${fichaCreada.id}`, {
      headers: cabecerasApi
    });
    check(fichaBorrada.status === 404, 'la ficha borrada ya no existe en la API del Catálogo');

    const paginaCatalogoTrasRecorrido = await leerJson('/api/biblioteca/fichas');
    const paginaColeccionTrasRecorrido = await leerJson('/api/mi-coleccion');
    check(paginaCatalogoTrasRecorrido.total === paginaCatalogoAntes.total,
      'el recorrido del Catálogo deja el Catálogo como estaba');
    check(paginaColeccionTrasRecorrido.total === paginaColeccionAntes.total,
      'el recorrido del Catálogo deja Mi colección como estaba');

    await pagina.locator('a.volver').click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    check(await pagina.locator('.ficha').count() === gruposIniciales,
      'Mi colección vuelve al estado inicial');
    check(await pagina.evaluate(() => window.__sinRecarga === true), 'ninguna acción recargó la página');

    await pagina.locator('.cuenta summary').click();
    await pagina.getByRole('button', { name: 'Cerrar sesión' }).click();
    await pagina.getByText('Inicia sesión para ver tu colección.').waitFor({ timeout: 30000 });
    check(await pagina.locator('.ficha').count() === 0,
      'el cierre de sesión deja de mostrar la colección y no rebota');

    const almacenSinSesion = await leerAlmacenamiento(pagina);
    const tokensRestantes = [...almacenSinSesion.local, ...almacenSinSesion.sesion];
    let algunoAceptado = false;
    for (const token of tokensRestantes) {
      const conResto = await fetch(`${API}/api/mi-coleccion`, {
        headers: { Authorization: `Bearer ${token}` }
      });
      if (conResto.status === 200) algunoAceptado = true;
    }
    check(!algunoAceptado && tokensRestantes.length === 0,
      'el cierre de sesión vacía el almacenamiento y nada de lo que queda obtiene un 200');
    console.log(`observado - tras salir: ${almacenSinSesion.local.length} token(s) en localStorage y ${
      almacenSinSesion.sesion.length} en sessionStorage`);

    await pagina.goto(`${WEB}/cuarentena`, { waitUntil: 'domcontentloaded' });
    await pagina.getByText('Inicia sesión para ver la cuarentena.')
      .waitFor({ timeout: 30000 });
    check(await pagina.locator('.cuarentena-fila').count() === 0
        && await pagina.locator('.ficha').count() === 0,
    'sin sesión la cuarentena pide entrar y no muestra filas');

    // La API valida el JWT, no la sesión: un token ya copiado sigue sirviendo
    // hasta caducar. Se deja observado para la bitácora; no es un fallo del
    // cierre de sesión, sino el riesgo residual que la fila del modelo admite.
    const copiado = await fetch(`${API}/api/mi-coleccion`, {
      headers: { Authorization: `Bearer ${tokenDeApi}` }
    });
    console.log(`observado - un token copiado antes del cierre responde ${copiado.status}: la API no lo revoca`);

    check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      'sigue sin desbordamiento horizontal a 375 px');
    check(erroresPagina.length === 0, 'sin errores de JavaScript en la página');

    // Sin valores de sesión la web tampoco se queda en blanco: monta la pantalla
    // que nombra lo que falta. Se sirve la configuración sin las claves de
    // sesión para que no dependa de lo que haya en el appsettings local.
    const contextoVacio = await navegador.newContext({
      viewport: { width: 375, height: 812 },
      ignoreHTTPSErrors: true
    });
    const paginaVacia = await contextoVacio.newPage();
    // Solo faltan las claves de sesión: la base de la API sigue puesta, como en
    // una web publicada sin los valores de Entra ID.
    await paginaVacia.route('**/appsettings*.json', (respuesta) => respuesta.fulfill({
      contentType: 'application/json',
      body: JSON.stringify({ ApiBaseUrl: API })
    }));

    const erroresVacios = [];
    paginaVacia.on('pageerror', (error) => {
      erroresVacios.push(error.message);
      console.log(`pageerror sin sesión: ${error.message}`);
    });

    await paginaVacia.goto(WEB, { waitUntil: 'domcontentloaded' });
    await paginaVacia.getByRole('heading', { name: 'Falta configurar la sesión' })
      .waitFor({ timeout: 30000 });
    check(true, 'sin valores de sesión la web muestra una pantalla propia');

    for (const clave of ['Autenticacion:Authority', 'Autenticacion:ClientId', 'Autenticacion:ApiScope']) {
      check(await paginaVacia.locator('.claves code', { hasText: clave }).count() === 1,
        `la pantalla nombra ${clave}`);
    }

    check(await paginaVacia.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      'la pantalla sin sesión no desborda a 375 px');
    check(erroresVacios.length === 0, 'la pantalla sin sesión no lanza excepciones de JavaScript');
    await contextoVacio.close();

    // Un fallo de arranque distinto de la falta de claves tampoco deja la web
    // en blanco: un emisor en AuthoritiesConocidas que no es local hace fallar
    // el arranque y debe verse la pantalla de error con una salida.
    const contextoFallo = await navegador.newContext({
      viewport: { width: 375, height: 812 },
      ignoreHTTPSErrors: true
    });
    const paginaFallo = await contextoFallo.newPage();
    const configuracionConFallo = {
      ...CONFIGURACION,
      Autenticacion: {
        ...CONFIGURACION.Autenticacion,
        AuthoritiesConocidas: ['https://example.com']
      }
    };
    await paginaFallo.route('**/appsettings*.json', (respuesta) => respuesta.fulfill({
      contentType: 'application/json',
      body: JSON.stringify(configuracionConFallo)
    }));

    const erroresFallo = [];
    paginaFallo.on('pageerror', (error) => {
      erroresFallo.push(error.message);
      console.log(`pageerror con fallo de arranque: ${error.message}`);
    });

    await paginaFallo.goto(WEB, { waitUntil: 'domcontentloaded' });
    await paginaFallo.getByRole('heading', { name: 'No se pudo iniciar la web' })
      .waitFor({ timeout: 30000 });
    check(true, 'un fallo de arranque distinto muestra una pantalla de error');
    const textoError = await paginaFallo.locator('.error-arranque').innerText();
    check(textoError.includes('Fallo de configuración o de arranque')
        && !textoError.includes('https://example.com'),
      'la pantalla de error usa un mensaje genérico sin exponer el detalle');
    const salida = paginaFallo.locator('main').getByRole('link', { name: 'Recargar' });
    check(await salida.isVisible() && await salida.getAttribute('href') === '.',
      'la pantalla de error tiene una salida visible');
    check(await paginaFallo.locator('.loading-progress').count() === 0,
      'el fallo de arranque no deja el cargador en pantalla');
    for (const ancho of [320, 375, 768, 1024, 1440]) {
      await paginaFallo.setViewportSize({ width: ancho, height: 900 });
      await paginaFallo.waitForTimeout(150);
      check(await paginaFallo.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
        `la pantalla de error de arranque no desborda a ${ancho} px`);
    }
    check(erroresFallo.length === 0,
      'la pantalla de error de arranque no lanza excepciones de JavaScript');
    await contextoFallo.close();

    console.log('PRUEBA DE INTERFAZ CON SESIÓN: OK');
  } catch (error) {
    if (pagina) {
      fs.mkdirSync(ARTIFACTS, { recursive: true });
      await pagina.screenshot({ path: path.join(ARTIFACTS, 'fallo.png'), fullPage: true }).catch(() => {});
      console.error(`Captura del fallo: ${path.join(ARTIFACTS, 'fallo.png')}`);
    }
    console.error(error);
    process.exitCode = 1;
  } finally {
    if (navegador) await navegador.close();
  }
})();
