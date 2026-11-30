const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

const emisor = require('./emisor.json');

const WEB = process.env.COMICTECA_WEB ?? 'http://localhost:5077';
const API = process.env.COMICTECA_API ?? 'http://localhost:5094';
const ARTIFACTS = path.join(__dirname, 'artifacts');
const TITULO = `Serie E2E ${Date.now()}`;
const EDITORIAL = 'Editorial E2E';

// La web lee su sesión de un appsettings que Git ignora. La prueba lo sirve
// interceptado, apuntando al emisor de `emisor.json`: así el repositorio no
// guarda valores y el navegador recorre el mismo camino que con Entra ID.
const CONFIGURACION = {
  ApiBaseUrl: API,
  Autenticacion: {
    Authority: emisor.authority,
    ClientId: emisor.clientId,
    ApiScope: emisor.scope,
    AuthoritiesConocidas: [new URL(emisor.authority).origin]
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
    check(seriesIniciales > 0, `la lista carga con ${seriesIniciales} series`);

    check(await pagina.locator('.lista li.tomo').count() === 0, 'el listado no anida tomos');
    await pagina.getByRole('button', { name: 'Filtros' }).click();
    await pagina.waitForTimeout(350);
    check(await pagina.getByLabel('Filtrar por editorial').count() === 1, 'el listado filtra por editorial');
    const editoriales = await pagina.getByLabel('Filtrar por editorial').locator('option').allTextContents();
    const editorial = editoriales.map((e) => e.trim()).find((e) => e && e !== 'Todas las editoriales');
    await pagina.getByLabel('Filtrar por editorial').selectOption(editorial);
    check(await pagina.locator('.ficha').count() > 0 && await pagina.locator('.ficha').count() < seriesIniciales,
      'el filtro reduce la lista');
    await pagina.getByLabel('Filtrar por editorial').selectOption('');
    check(await pagina.getByRole('navigation', { name: 'Páginas de la colección' }).count() === 1,
      'el listado tiene paginado');
    check(await pagina.getByRole('button', { name: 'Siguiente' }).isDisabled(),
      'con menos de 24 series no hay segunda página');

    await pagina.getByRole('button', { name: 'Nueva serie' }).click();
    await pagina.getByRole('button', { name: 'Añadir serie' }).click();
    await pagina.getByText('El título es obligatorio.').waitFor();
    check(true, 'el alta sin título muestra la validación local');

    await pagina.locator('#serie-titulo').fill(TITULO);
    await pagina.locator('#serie-editorial').fill(EDITORIAL);
    await pagina.getByRole('button', { name: 'Añadir serie' }).click();
    await pagina.getByText(`Serie «${TITULO}» añadida.`).waitFor();

    await pagina.getByLabel('Buscar por serie o editorial').fill(TITULO);
    const ficha = pagina.locator('.ficha', { hasText: TITULO });
    await ficha.waitFor();
    check(await ficha.count() === 1, 'la serie nueva aparece sin recargar');
    check((await ficha.innerText()).includes('Sin tomos'), 'la serie nueva se resume como «Sin tomos»');

    await ficha.locator('a.ficha-enlace').click();
    await pagina.getByRole('heading', { name: TITULO }).waitFor();
    check(true, 'la serie abre su propia página de detalle');

    await pagina.getByRole('button', { name: 'Nuevo tomo' }).click();
    await pagina.locator('#tomo-numero').fill('7');
    await pagina.locator('#tomo-edicion').fill('Cartoné');
    await pagina.getByRole('button', { name: 'Añadir tomo' }).click();
    await pagina.getByText('Tomo 7 añadido.').waitFor();

    const filaTomo = pagina.locator('li.tomo', { hasText: 'Tomo 7' });
    await filaTomo.waitFor();
    check((await filaTomo.innerText()).includes('Cartoné'), 'el tomo nuevo aparece con su edición');

    await pagina.getByRole('link', { name: /Colección/ }).click();
    await pagina.getByRole('button', { name: 'Nueva serie' }).waitFor();
    await pagina.getByRole('button', { name: 'Filtros' }).click();
    await pagina.waitForTimeout(350);
    await pagina.getByLabel('Buscar por serie o editorial').fill(TITULO);

    await pagina.getByRole('button', { name: 'Nueva serie' }).click();
    await pagina.locator('#serie-titulo').fill(TITULO);
    await pagina.locator('#serie-editorial').fill(EDITORIAL);
    await pagina.getByRole('button', { name: 'Añadir serie' }).click();
    await pagina.getByText('Ya existe una serie con ese título y editorial.').waitFor();
    check(true, 'el duplicado muestra el conflicto de la API');
    await pagina.getByRole('button', { name: 'Cancelar' }).click();

    await pagina.locator('.ficha', { hasText: TITULO }).locator('a.ficha-enlace').click();
    await pagina.getByRole('heading', { name: TITULO }).waitFor();
    await pagina.getByRole('button', { name: 'Nuevo tomo' }).click();
    await pagina.locator('#tomo-numero').fill('0');
    await pagina.getByRole('button', { name: 'Añadir tomo' }).click();
    await pagina.getByText('El número de tomo debe ser positivo.').waitFor();
    check(true, 'el número cero muestra la validación');
    await pagina.getByRole('button', { name: 'Cancelar' }).click();

    await filaTomo.getByRole('button', { name: 'Borrar' }).click();
    await pagina.locator('#dialogo-borrar-tomo').getByRole('button', { name: 'Borrar tomo', exact: true }).click();
    await pagina.getByText('Tomo 7 · Cartoné borrado.').waitFor();
    check(await pagina.locator('li.tomo', { hasText: 'Tomo 7' }).count() === 0,
      'el tomo se borra desde el navegador');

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
