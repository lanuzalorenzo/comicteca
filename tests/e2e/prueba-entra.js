'use strict';

// Prueba de interfaz del modo Entra ID. Recorre el flujo real de MSAL contra
// el emisor OIDC de prueba (HTTPS con certificado efímero): inicio de sesión,
// token en el almacenamiento, diagnóstico, recarga, cierre y pantallas de
// configuración. Los valores salen de `emisor.json`.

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

const CONFIGURACION = {
  ApiBaseUrl: API,
  Autenticacion: {
    Modo: 'EntraId',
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

(async () => {
  let navegador;
  let pagina;

  try {
    await esperarServidor(`${API}/health`);
    await esperarServidor(WEB);

    const anonimo = await fetch(`${API}/api/mi-coleccion`);
    check(anonimo.status === 401, 'la API rechaza la lectura sin sesión');

    navegador = await chromium.launch();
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
    await pagina.getByText('Inicia sesión para ver tu colección.').waitFor({ timeout: 30000 });
    check(true, 'sin sesión la web pide entrar y no llama a la API');

    // La pantalla de acceso del modo local no expone el formulario de clave.
    await pagina.goto(`${WEB}/acceso`, { waitUntil: 'domcontentloaded' });
    await pagina.getByText('Acceso con Entra ID').waitFor({ timeout: 30000 });
    check(await pagina.getByLabel('Clave de acceso').count() === 0,
      'en modo Entra ID la pantalla de acceso no pide clave local');

    await pagina.goto(WEB, { waitUntil: 'domcontentloaded' });
    await pagina.getByRole('button', { name: 'Iniciar sesión' }).click();
    await pagina.getByRole('heading', { name: 'Mi colección', level: 1 }).waitFor({ timeout: 60000 });
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    check((await pagina.locator('.cuenta summary').innerText()).includes(emisor.nombre),
      'la sesión del emisor de prueba llega a la interfaz');
    check((await pagina.locator('.detalle-cabecera .editorial').innerText()).trim()
        === 'Tengo: 30 · Leído: 0',
    'el resumen de Mi colección muestra los estados de la cuenta');
    check(await pagina.evaluate(() => localStorage.getItem('comicteca.clave')) === null,
      'el modo Entra ID no guarda ninguna clave local');
    await pagina.evaluate(() => localStorage.setItem('comicteca.clave', 'clave-ajena'));
    await pagina.reload({ waitUntil: 'domcontentloaded' });
    await pagina.getByRole('heading', { name: 'Mi colección', level: 1 }).waitFor({ timeout: 60000 });
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    check(await pagina.evaluate(() => localStorage.getItem('comicteca.clave')) === null,
      'el modo Entra ID limpia la clave local al arrancar');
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
    const esperarInicio = async () => {
      await pagina.getByRole('heading', { name: 'Mi colección', level: 1 }).waitFor({ timeout: 30000 });
    };

    // El diagnóstico muestra la cuenta y la caducidad del token, nunca el token.
    await abrirMenuCuenta();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Diagnóstico' }).click();
    await pagina.getByRole('heading', { name: 'Diagnóstico' }).waitFor({ timeout: 30000 });
    await pagina.locator('.diagnostico dd', { hasText: 'correcto (200)' }).waitFor({ timeout: 30000 });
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
    await pagina.screenshot({ path: path.join(ARTIFACTS, 'diagnostico-entra-375.png'), fullPage: true });

    await pagina.getByRole('link', { name: /Colección/ }).click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    await cerrarMenuCuenta();

    // La sesión sobrevive a recargar la página.
    await pagina.reload({ waitUntil: 'domcontentloaded' });
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });
    check((await pagina.locator('.cuenta summary').innerText()).includes(emisor.nombre),
      'la sesión sobrevive a recargar la página');
    check(await pagina.evaluate(() => window.__sinRecarga === undefined),
      'la recarga es real en la prueba de persistencia');

    for (const ancho of [320, 375, 768, 1024, 1440]) {
      await pagina.setViewportSize({ width: ancho, height: 900 });
      await pagina.waitForTimeout(150);
      check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
        `sin desbordamiento horizontal a ${ancho} px`);
    }
    await pagina.setViewportSize({ width: 375, height: 900 });
    await pagina.waitForTimeout(150);

    // El token de la API vive en el almacenamiento y vale contra la API.
    const almacenConSesion = await leerAlmacenamiento(pagina);
    const tokenDeApi = [...almacenConSesion.local, ...almacenConSesion.sesion]
      .find((token) => audienciaDelToken(token) === emisor.audience);
    check(Boolean(tokenDeApi),
      'con sesión MSAL deja el token de la API en el almacenamiento del navegador');
    check(!almacenConSesion.local.includes(tokenDeApi),
      'el token de la API no queda en localStorage: vive en la sesión de la pestaña');
    const conToken = await fetch(`${API}/api/mi-coleccion`, {
      headers: { Authorization: `Bearer ${tokenDeApi}` }
    });
    check(conToken.status === 200, 'el token guardado vale contra la API con la sesión abierta');

    const cabecerasApi = { Authorization: `Bearer ${tokenDeApi}` };
    const leerJson = async (ruta) => {
      const respuesta = await fetch(`${API}${ruta}`, { headers: cabecerasApi });
      check(respuesta.ok, `la API responde ${respuesta.status} a ${ruta}`);
      return respuesta.json();
    };
    const cuarentenaAntes = await leerJson('/api/cuarentena');
    check(cuarentenaAntes.length === 0, 'la cuarentena arranca vacía');
    const sinSesionCuarentena = await fetch(`${API}/api/cuarentena`);
    check(sinSesionCuarentena.status === 401,
      'la API rechaza la lectura de la cuarentena sin sesión');

    await abrirMenuCuenta();
    await pagina.locator('.cuenta-menu').getByRole('link', { name: 'Cuarentena' }).click();
    await pagina.getByText('No hay filas en cuarentena.').waitFor({ timeout: 30000 });
    check(await pagina.locator('.cuarentena-fila').count() === 0,
      'sin filas sin conciliar la cuarentena muestra el estado vacío');
    await cerrarMenuCuenta();

    await pagina.locator('a.volver').click();
    await esperarInicio();
    await pagina.locator('.ficha').first().waitFor({ timeout: 30000 });

    // El cierre de sesión limpia el almacenamiento y vuelve al inicio.
    await abrirMenuCuenta();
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

    await pagina.goto(`${WEB}/cuarentena`, { waitUntil: 'domcontentloaded' });
    await pagina.getByText('Inicia sesión para ver la cuarentena.')
      .waitFor({ timeout: 30000 });
    check(await pagina.locator('.cuarentena-fila').count() === 0
        && await pagina.locator('.ficha').count() === 0,
    'sin sesión la cuarentena pide entrar y no muestra filas');

    const copiado = await fetch(`${API}/api/mi-coleccion`, {
      headers: { Authorization: `Bearer ${tokenDeApi}` }
    });
    console.log(`observado - un token copiado antes del cierre responde ${copiado.status}: la API no lo revoca`);

    check(erroresPagina.length === 0, 'sin errores de JavaScript en la página');

    // Sin valores de sesión la web no se queda en blanco: monta la pantalla
    // que nombra lo que falta.
    const contextoVacio = await navegador.newContext({
      viewport: { width: 375, height: 812 },
      ignoreHTTPSErrors: true
    });
    const paginaVacia = await contextoVacio.newPage();
    await paginaVacia.route('**/appsettings*.json', (respuesta) => respuesta.fulfill({
      contentType: 'application/json',
      body: JSON.stringify({ ApiBaseUrl: API, Autenticacion: { Modo: 'EntraId' } })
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

    // Un fallo de arranque distinto muestra la pantalla de error con salida y
    // sin exponer el detalle.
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

    console.log('PRUEBA DE INTERFAZ CON ENTRA ID: OK');
  } catch (error) {
    if (pagina) {
      fs.mkdirSync(ARTIFACTS, { recursive: true });
      await pagina.screenshot({ path: path.join(ARTIFACTS, 'fallo-entra.png'), fullPage: true }).catch(() => {});
      console.error(`Captura del fallo: ${path.join(ARTIFACTS, 'fallo-entra.png')}`);
    }
    console.error(error);
    process.exitCode = 1;
  } finally {
    if (navegador) await navegador.close();
  }
})();
