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
const TITULO = `Serie E2E ${Date.now()}`;
const EDITORIAL = 'Editorial E2E';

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

    const anonimo = await fetch(`${API}/api/series`);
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
    await pagina.getByText('Inicia sesión para ver la colección.').waitFor({ timeout: 30000 });
    check(true, 'sin sesión la web pide entrar y no llama a la API');

    await pagina.getByRole('button', { name: 'Iniciar sesión' }).click();
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor({ timeout: 60000 });
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    check((await pagina.locator('.cuenta summary').innerText()).includes(emisor.nombre),
      'la sesión del emisor de prueba llega a la interfaz');
    await pagina.evaluate(() => { window.__sinRecarga = true; });

    check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      'sin desbordamiento horizontal a 375 px');

    const seriesIniciales = await pagina.locator('.ficha').count();
    check(seriesIniciales === 24, `la lista carga con ${seriesIniciales} series en la primera página`);

    // La paginación se pide al servidor y avisa mientras espera la respuesta.
    // La ruta de la página 2 se retiene para comprobar el estado de carga real.
    let soltarPaginaDos;
    const esperaPaginaDos = new Promise((resolver) => { soltarPaginaDos = resolver; });
    let avisarPeticionDetenida;
    const peticionDetenida = new Promise((resolver) => { avisarPeticionDetenida = resolver; });
    const esPaginaDos = (url) =>
      url.pathname.endsWith('/api/series') && url.searchParams.get('pagina') === '2';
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
    check(await pagina.locator('.ficha').count() === 6, 'la página 2 muestra las seis series restantes');
    check(await pagina.locator('.ficha .titulo').first().innerText() !== primerTitulo,
      'la lista cambia al pasar de página');
    check(!(await pagina.getByRole('button', { name: 'Anterior' }).isDisabled()),
      'en la página 2 se puede volver');
    check(await pagina.getByRole('button', { name: 'Siguiente' }).isDisabled(),
      'en la última página no hay siguiente');
    await pagina.unroute(esPaginaDos, retenerPaginaDos);

    const respuestaPaginaUno = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/series') && url.searchParams.get('pagina') === '1';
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

    check(await pagina.locator('.lista li.tomo').count() === 0, 'el listado no anida tomos');
    await pagina.getByRole('button', { name: 'Filtros' }).click();
    await pagina.waitForTimeout(350);
    check(await pagina.getByLabel('Filtrar por editorial').count() === 1, 'el listado filtra por editorial');
    const editoriales = await pagina.getByLabel('Filtrar por editorial').locator('option').allTextContents();
    const editorial = editoriales.map((e) => e.trim()).find((e) => e && e !== 'Todas las editoriales');
    const respuestaEditorial = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/series') && url.searchParams.get('editorial') === editorial;
    });
    await pagina.getByLabel('Filtrar por editorial').selectOption(editorial);
    check((await respuestaEditorial).ok(), 'la API aplica el filtro de editorial');
    await pagina.waitForFunction((inicial) => document.querySelectorAll('.ficha').length < inicial,
      seriesIniciales);
    check(await pagina.locator('.ficha').count() > 0 && await pagina.locator('.ficha').count() < seriesIniciales,
      'el filtro reduce la lista');
    const respuestaLimpiar = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/series') && !url.searchParams.has('editorial');
    });
    await pagina.getByLabel('Filtrar por editorial').selectOption('');
    check((await respuestaLimpiar).ok(), 'la API retira el filtro de editorial');
    await pagina.waitForFunction((inicial) => document.querySelectorAll('.ficha').length === inicial,
      seriesIniciales);
    check(await pagina.getByRole('navigation', { name: 'Páginas de la colección' }).count() === 1,
      'el listado tiene paginado');

    await pagina.getByRole('button', { name: 'Nueva serie' }).click();
    await pagina.getByRole('button', { name: 'Añadir serie' }).click();
    await pagina.getByText('El título es obligatorio.').waitFor();
    check(true, 'el alta sin título muestra la validación local');

    await pagina.locator('#serie-titulo').fill(TITULO);
    await pagina.locator('#serie-editorial').fill(EDITORIAL);
    await pagina.getByRole('button', { name: 'Añadir serie' }).click();
    await pagina.getByText(`Serie «${TITULO}» añadida.`).waitFor();

    const respuestaBusqueda = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/series') && url.searchParams.get('texto') === TITULO;
    });
    await pagina.getByLabel('Buscar por serie o editorial').fill(TITULO);
    check((await respuestaBusqueda).ok(), 'la API aplica la búsqueda por texto');
    const ficha = pagina.locator('.ficha', { hasText: TITULO });
    await ficha.waitFor();
    check(await ficha.count() === 1, 'la serie nueva aparece sin recargar');
    check((await ficha.innerText()).includes('Sin tomos'), 'la serie nueva se resume como «Sin tomos»');

    await ficha.locator('a.ficha-enlace').click();
    await pagina.getByRole('heading', { name: TITULO }).waitFor();
    await pagina.getByText('El alta de tomos se hará desde la Biblioteca.').waitFor();
    check(await pagina.getByRole('button', { name: 'Nuevo tomo' }).count() === 0,
      'el detalle no ofrece alta libre de tomos');
    check(await pagina.locator('li.tomo').count() === 0,
      'una serie nueva no tiene tomos');
    check(true, 'la serie abre su página de detalle y remite a la Biblioteca');

    await pagina.getByRole('link', { name: /Colección/ }).click();
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor();
    await pagina.getByRole('button', { name: 'Filtros' }).click();
    await pagina.waitForTimeout(350);
    const respuestaBusquedaVuelta = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/series') && url.searchParams.get('texto') === TITULO;
    });
    await pagina.getByLabel('Buscar por serie o editorial').fill(TITULO);
    await respuestaBusquedaVuelta;
    await pagina.locator('.ficha', { hasText: TITULO }).waitFor();

    await pagina.getByRole('button', { name: 'Nueva serie' }).click();
    await pagina.locator('#serie-titulo').fill(TITULO);
    await pagina.locator('#serie-editorial').fill(EDITORIAL);
    await pagina.getByRole('button', { name: 'Añadir serie' }).click();
    await pagina.getByText('Ya existe una serie con ese título y editorial.').waitFor();
    check(true, 'el duplicado muestra el conflicto de la API');
    await pagina.getByRole('button', { name: 'Cancelar' }).click();

    await pagina.locator('.ficha', { hasText: TITULO }).locator('a.ficha-enlace').click();
    await pagina.getByRole('heading', { name: TITULO }).waitFor();
    await pagina.getByText('El alta de tomos se hará desde la Biblioteca.').waitFor();
    check(await pagina.locator('li.tomo').count() === 0,
      'el detalle mantiene el aviso de Biblioteca sin alta libre');

    await pagina.getByRole('button', { name: 'Borrar serie' }).click();
    await pagina.getByRole('button', { name: 'Sí, borrar serie' }).click();
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor();
    check(await pagina.locator('.ficha', { hasText: TITULO }).count() === 0,
      'la serie se borra desde el navegador');

    check(await pagina.locator('.ficha').count() === seriesIniciales, 'la lista vuelve al estado inicial');
    check(await pagina.evaluate(() => window.__sinRecarga === true), 'ninguna acción recargó la página');

    // El panel de filtros arranca plegado y se abre y se pliega con su botón.
    await pagina.getByRole('button', { name: 'Filtros' }).click();
    await pagina.waitForTimeout(350);
    check(await pagina.locator('#panel-filtros').isVisible(), 'el panel de filtros se abre');
    await pagina.getByRole('button', { name: 'Ocultar filtros' }).click();
    await pagina.waitForTimeout(350);
    check(!(await pagina.locator('#panel-filtros').isVisible()), 'el panel de filtros se pliega');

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
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor({ timeout: 30000 });
    check(await pagina.locator('.ficha').count() === seriesIniciales,
      'el diagnóstico vuelve a la colección con la sesión abierta');
    if (await pagina.locator('details.cuenta').evaluate((menu) => menu.open)) {
      await pagina.locator('.cuenta summary').click();
    }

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
    const conToken = await fetch(`${API}/api/series`, {
      headers: { Authorization: `Bearer ${tokenDeApi}` }
    });
    check(conToken.status === 200, 'el token guardado vale contra la API con la sesión abierta');

    // La cuarentena se abre desde el menú de la cuenta, separada de la
    // colección y de la Biblioteca. Se recorren carga, vacío, error con
    // reintento, fila sin conciliar y ausencia de acciones de escritura.
    const cabecerasApi = { Authorization: `Bearer ${tokenDeApi}` };
    const leerJson = async (ruta) => {
      const respuesta = await fetch(`${API}${ruta}`, { headers: cabecerasApi });
      check(respuesta.ok, `la API responde ${respuesta.status} a ${ruta}`);
      return respuesta.json();
    };
    const paginaSeriesAntes = await leerJson('/api/series');
    const paginaBibliotecaAntes = await leerJson('/api/biblioteca/fichas');
    const cuarentenaAntes = await leerJson('/api/cuarentena');
    check(cuarentenaAntes.length === 0, 'la cuarentena arranca vacía');
    const sinSesionCuarentena = await fetch(`${API}/api/cuarentena`);
    check(sinSesionCuarentena.status === 401,
      'la API rechaza la lectura de la cuarentena sin sesión');

    const esCuarentena = (url) => url.pathname.endsWith('/api/cuarentena');
    const cerrarMenuCuenta = async () => {
      const abierto = await pagina.locator('details.cuenta').evaluate((menu) => menu.open);
      if (abierto) await pagina.locator('.cuenta summary').click();
    };
    const abrirMenuCuenta = async () => {
      const abierto = await pagina.locator('details.cuenta').evaluate((menu) => menu.open);
      if (!abierto) await pagina.locator('.cuenta summary').click();
    };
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
        && (await pagina.locator('.cuarentena-ayuda').textContent()).includes('Biblioteca'),
    'la cabecera de cuarentena declara la solo lectura y su separación de Biblioteca');
    await cerrarMenuCuenta();
    await pagina.screenshot({
      path: path.join(ARTIFACTS, 'cuarentena-vacia-375.png'),
      fullPage: true
    });

    await pagina.locator('a.volver').click();
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor({ timeout: 30000 });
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
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor({ timeout: 30000 });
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

    const paginaSeriesDespues = await leerJson('/api/series');
    const paginaBibliotecaDespues = await leerJson('/api/biblioteca/fichas');
    check(paginaSeriesDespues.total === paginaSeriesAntes.total,
      'la cuarentena no altera el recuento de la colección');
    check(paginaBibliotecaDespues.total === paginaBibliotecaAntes.total,
      'la cuarentena no altera el recuento de la Biblioteca');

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
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor({ timeout: 30000 });
    if (await pagina.locator('details.cuenta').evaluate((menu) => menu.open)) {
      await pagina.locator('.cuenta summary').click();
    }

    // Biblioteca: alta con código ausente desde la colección, validación
    // local, búsqueda por EAN, «Lo tengo», serie creada y limpieza borrando
    // primero la serie y después la ficha.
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
    const tituloFicha = `Ficha Biblioteca E2E ${Date.now()}`;
    const coleccionFicha = 'Coleccion E2E';
    const editorialFicha = 'Editorial Biblioteca E2E';

    const resumenEsperadoBiblioteca = paginaBibliotecaAntes.total === 1
      ? '1 ficha'
      : `${paginaBibliotecaAntes.total} fichas`;
    await abrirMenuCuenta();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Biblioteca' }).click();
    await pagina.getByRole('heading', { name: 'Biblioteca', level: 1 }).waitFor({ timeout: 30000 });
    await pagina.locator('.biblioteca-resumen').waitFor({ timeout: 30000 });
    await cerrarMenuCuenta();
    check((await pagina.locator('.biblioteca-resumen').innerText()).trim().toLowerCase()
        === resumenEsperadoBiblioteca.toLowerCase(),
    'la Biblioteca se abre con el recuento de fichas');
    check((await pagina.locator('.biblioteca-ayuda').innerText()).includes('separado')
        || (await pagina.locator('.biblioteca-ayuda').innerText()).includes('colección'),
    'la cabecera de la Biblioteca declara su separación de la colección');

    await pagina.locator('a.volver').click();
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor({ timeout: 30000 });
    await pagina.getByRole('button', { name: 'Filtros' }).click();
    await pagina.waitForTimeout(350);
    check(await pagina.getByRole('button', { name: 'Escanear código' }).isVisible(),
      'el panel de filtros de la colección ofrece escanear código');
    check(await pagina.evaluate(() => window.__llamadasCamara === 0),
      'abrir los filtros no pide la cámara');
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Escanear código' }).click();
    await pagina.getByText('No se ha dado permiso para usar la cámara. Actívalo en el navegador e inténtalo de nuevo.')
      .waitFor({ timeout: 30000 });
    check(await pagina.evaluate(() => window.__llamadasCamara === 1),
      'el permiso de cámara se pide solo al pulsar Escanear');
    check(await pagina.locator('#filtro-codigo').isEditable(),
      'si se deniega la cámara se puede escribir el código a mano');
    await pagina.locator('#filtro-codigo').fill(codigoBiblioteca);
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Buscar', exact: true }).click();
    await pagina.getByText(`El código ${codigoBiblioteca} no está en la Biblioteca.`).waitFor({ timeout: 30000 });
    check(await pagina.locator('.aviso-codigo a').getAttribute('href')
        === `/biblioteca?codigo=${codigoBiblioteca}&nueva=1`,
    'un código sin ficha ofrece abrir la Biblioteca para crearla');
    await pagina.locator('.aviso-codigo a').click();
    await pagina.locator('#dialogo-ficha').waitFor({ state: 'visible', timeout: 30000 });
    check(await pagina.locator('#ficha-codigo').inputValue() === codigoBiblioteca,
      'la Biblioteca abre el alta con el código ausente precargado');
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
    check((await respuestaAltaFicha).ok(), 'la API crea la ficha de Biblioteca');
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
    check((await respuestaEditarFicha).ok(), 'la API actualiza la ficha de Biblioteca');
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
    await pagina.getByRole('button', { name: 'Buscar en la Biblioteca' }).click();
    check((await respuestaBuscarBiblioteca).ok(), 'la API busca la ficha por EAN');
    await pagina.getByText(`Ficha localizada para el código ${codigoBiblioteca}.`)
      .waitFor({ timeout: 30000 });
    check(await pagina.locator('.biblioteca-ficha', { hasText: tituloFicha }).count() === 1,
      'la Biblioteca localiza la ficha por su código');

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
    check(await fichaImportada.count() === 1, 'la ficha importada aparece en la Biblioteca');
    await fichaImportada.getByRole('button', { name: `Borrar: ${tituloImportada}` }).click();
    await pagina.locator('#dialogo-borrar-ficha').getByRole('button', { name: 'Sí, borrar ficha' }).click();
    await pagina.getByText(`Ficha «${tituloImportada}» borrada.`).waitFor({ timeout: 30000 });
    check(await pagina.locator('.biblioteca-ficha', { hasText: tituloImportada }).count() === 0,
      'la ficha importada se puede borrar');

    for (const ancho of [320, 375, 768, 1024, 1440]) {
      await pagina.setViewportSize({ width: ancho, height: 900 });
      await pagina.waitForTimeout(150);
      check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
        `la Biblioteca no desborda horizontalmente a ${ancho} px`);
    }
    await pagina.setViewportSize({ width: 375, height: 900 });
    await pagina.waitForTimeout(150);
    await pagina.screenshot({ path: path.join(ARTIFACTS, 'biblioteca-375.png'), fullPage: true });

    await pagina.locator('a.volver').click();
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor({ timeout: 30000 });
    await pagina.getByRole('button', { name: 'Filtros' }).click();
    await pagina.waitForTimeout(350);
    await pagina.locator('#filtro-codigo').fill(codigoBiblioteca);
    const respuestaCodigoConFicha = pagina.waitForResponse((respuesta) => {
      const url = new URL(respuesta.url());
      return url.pathname.endsWith('/api/biblioteca/fichas')
        && url.searchParams.get('codigo') === codigoBiblioteca;
    });
    await pagina.locator('form.busqueda-codigo').getByRole('button', { name: 'Buscar', exact: true }).click();
    check((await respuestaCodigoConFicha).ok(), 'la colección consulta la Biblioteca si el código no tiene tomo');
    await pagina.waitForURL(/\/biblioteca\?codigo=/, { timeout: 30000 });
    await pagina.getByText(`Ficha localizada para el código ${codigoBiblioteca}.`)
      .waitFor({ timeout: 30000 });
    check(true, 'buscar un código con ficha en la Biblioteca abre la ficha');

    const respuestaAltaColeccion = pagina.waitForResponse((respuesta) =>
      /\/api\/biblioteca\/fichas\/[^/]+\/coleccion$/.test(new URL(respuesta.url()).pathname)
      && respuesta.request().method() === 'POST');
    await pagina.locator('.biblioteca-ficha', { hasText: tituloFicha })
      .getByRole('button', { name: `Lo tengo: ${tituloFicha}` }).click();
    check((await respuestaAltaColeccion).ok(), 'la API añade la ficha a la colección');
    await pagina.waitForURL(/\/serie\/[0-9a-f-]+/, { timeout: 30000 });
    await pagina.getByRole('heading', { name: tituloFicha, level: 1 }).waitFor({ timeout: 30000 });
    await pagina.getByText(`«${tituloFicha}» añadido a tu colección.`).waitFor({ timeout: 30000 });
    check(true, 'Lo tengo muestra la confirmación en la serie creada');
    const serieIdBiblioteca = new URL(pagina.url()).pathname.split('/').pop();
    check(Boolean(serieIdBiblioteca), 'Lo tengo abre la serie creada');
    check(await pagina.locator('li.tomo').count() === 1, 'la serie contiene el tomo creado desde la ficha');

    await abrirMenuCuenta();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Biblioteca' }).click();
    await pagina.getByRole('heading', { name: 'Biblioteca', level: 1 }).waitFor({ timeout: 30000 });
    await cerrarMenuCuenta();
    const fichaEnlazada = pagina.locator('.biblioteca-ficha', { hasText: tituloFicha });
    await fichaEnlazada.waitFor({ timeout: 30000 });
    await fichaEnlazada.getByRole('button', { name: `Borrar: ${tituloFicha}` }).click();
    await pagina.locator('#dialogo-borrar-ficha').getByRole('button', { name: 'Sí, borrar ficha' }).click();
    await pagina.getByText('La ficha está vinculada a un tomo de la colección y no se puede borrar.')
      .waitFor({ timeout: 30000 });
    check(await pagina.locator('.biblioteca-ficha', { hasText: tituloFicha }).count() === 1,
      'una ficha vinculada a la colección no se borra');

    await pagina.goto(`${WEB}/serie/${serieIdBiblioteca}`, { waitUntil: 'domcontentloaded' });
    await pagina.getByRole('heading', { name: tituloFicha, level: 1 }).waitFor({ timeout: 30000 });
    check(true, 'la sesión sobrevive a recargar la página');
    await pagina.getByRole('button', { name: 'Borrar serie' }).click();
    await pagina.locator('#dialogo-borrar-serie').getByRole('button', { name: 'Sí, borrar serie' }).click();
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor({ timeout: 30000 });
    check(true, 'la serie creada desde la ficha se borra');

    await abrirMenuCuenta();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Biblioteca' }).click();
    await pagina.getByRole('heading', { name: 'Biblioteca', level: 1 }).waitFor({ timeout: 30000 });
    await cerrarMenuCuenta();
    const fichaSuelta = pagina.locator('.biblioteca-ficha', { hasText: tituloFicha });
    await fichaSuelta.waitFor({ timeout: 30000 });
    await fichaSuelta.getByRole('button', { name: `Borrar: ${tituloFicha}` }).click();
    await pagina.locator('#dialogo-borrar-ficha').getByRole('button', { name: 'Sí, borrar ficha' }).click();
    await pagina.getByText(`Ficha «${tituloFicha}» borrada.`).waitFor({ timeout: 30000 });
    check(await pagina.locator('.biblioteca-ficha', { hasText: tituloFicha }).count() === 0,
      'la ficha se borra cuando la serie ya no la enlaza');

    const paginaSeriesTrasBiblioteca = await leerJson('/api/series');
    const paginaBibliotecaTras = await leerJson('/api/biblioteca/fichas');
    check(paginaSeriesTrasBiblioteca.total === paginaSeriesAntes.total,
      'el recorrido de Biblioteca deja la colección como estaba');
    check(paginaBibliotecaTras.total === paginaBibliotecaAntes.total,
      'el recorrido de Biblioteca deja la Biblioteca como estaba');

    await pagina.locator('.cuenta summary').click();
    await pagina.getByRole('button', { name: 'Cerrar sesión' }).click();
    await pagina.getByText('Inicia sesión para ver la colección.').waitFor({ timeout: 30000 });
    check(await pagina.locator('.ficha').count() === 0,
      'el cierre de sesión deja de mostrar la colección y no rebota');

    const almacenSinSesion = await leerAlmacenamiento(pagina);
    const tokensRestantes = [...almacenSinSesion.local, ...almacenSinSesion.sesion];
    let algunoAceptado = false;
    for (const token of tokensRestantes) {
      const conResto = await fetch(`${API}/api/series`, {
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
    const copiado = await fetch(`${API}/api/series`, {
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
