const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright');

const emisor = require('./emisor.json');

const WEB = process.env.COMICTECA_WEB ?? `http://localhost:${process.env.COMICTECA_WEB_PORT ?? 5077}`;
const API = process.env.COMICTECA_API ?? `http://localhost:${process.env.COMICTECA_API_PORT ?? 5094}`;
const ARTIFACTS = path.join(__dirname, 'artifacts');
const AVISO_SEGURIDAD = 'https://github.com/lanuzalorenzo/comicteca/security/advisories/new';

const AUTORIDAD = (() => {
  const url = new URL(emisor.authority);
  if (process.env.COMICTECA_IDP_PORT) url.port = process.env.COMICTECA_IDP_PORT;
  return url.toString().replace(/\/$/, '');
})();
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

(async () => {
  let navegador;
  let pagina;

  try {
    await esperarServidor(`${API}/health`);
    await esperarServidor(WEB);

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

    const enlaceEntrada = pagina.getByRole('link', { name: 'Qué datos se guardan' });
    check(await enlaceEntrada.count() === 1,
      'la entrada enlaza al aviso de privacidad antes de iniciar sesión');
    check(new URL(await enlaceEntrada.getAttribute('href'), pagina.url()).pathname === '/privacidad',
      'el enlace de la entrada apunta a /privacidad');

    await enlaceEntrada.click();
    await pagina.getByRole('heading', { name: 'Privacidad', level: 1 }).waitFor({ timeout: 30000 });
    check(new URL(pagina.url()).pathname === '/privacidad',
      'el aviso de privacidad abre en /privacidad');

    for (const seccion of ['Qué se guarda', 'La sesión', 'Terceros y seguimiento', 'Contacto']) {
      check(await pagina.getByRole('heading', { name: seccion, level: 2 }).count() === 1,
        `el aviso tiene la sección «${seccion}»`);
    }

    const contenido = await pagina.locator('main').innerText();
    for (const texto of [
      'Comicteca es una aplicación personal del propietario',
      'No guarda fechas de compra o lectura, datos de pago, contactos ni identificadores de terceros',
      'El inicio de sesión lo gestiona Microsoft Entra ID',
      'No hay analítica, publicidad, píxeles de seguimiento ni scripts de terceros'
    ]) {
      check(contenido.includes(texto), `el aviso incluye «${texto}»`);
    }

    const enlaceSeguridad = pagina.getByRole('link', { name: 'aviso privado de vulnerabilidades' });
    check(await enlaceSeguridad.count() === 1,
      'el aviso enlaza al aviso privado de vulnerabilidades');
    check(await enlaceSeguridad.getAttribute('href') === AVISO_SEGURIDAD,
      `el enlace de seguridad apunta a ${AVISO_SEGURIDAD}`);
    check(((await enlaceSeguridad.getAttribute('rel')) ?? '').includes('noopener'),
      'el enlace externo usa rel=noopener');

    const volver = pagina.getByRole('link', { name: /Colección/ });
    check(new URL(await volver.getAttribute('href'), pagina.url()).pathname === '/',
      'el aviso enlaza de vuelta a la colección');
    for (const ancho of [320, 375, 768, 1024, 1440]) {
      await pagina.setViewportSize({ width: ancho, height: 812 });
      check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
        `el aviso no desborda horizontalmente a ${ancho} px`);
    }
    await pagina.setViewportSize({ width: 375, height: 812 });

    await volver.click();
    await pagina.getByRole('button', { name: 'Iniciar sesión' }).click();
    await pagina.getByRole('heading', { name: 'Mi colección', level: 1 }).waitFor({ timeout: 60000 });

    await pagina.locator('.cuenta summary').click();
    const enlaceCuenta = pagina.locator('.cuenta-menu').getByRole('link', { name: 'Privacidad' });
    check(await enlaceCuenta.count() === 1,
      'el menú de la cuenta enlaza al aviso de privacidad');
    check(new URL(await enlaceCuenta.getAttribute('href'), pagina.url()).pathname === '/privacidad',
      'el enlace de la cuenta apunta a /privacidad');

    await enlaceCuenta.click();
    await pagina.getByRole('heading', { name: 'Privacidad', level: 1 }).waitFor({ timeout: 30000 });
    check(new URL(pagina.url()).pathname === '/privacidad',
      'el aviso también se abre desde el menú de la cuenta');
    check((await pagina.locator('main').innerText()).includes('No hay analítica, publicidad'),
      'el aviso mantiene su texto con la sesión iniciada');
    check(erroresPagina.length === 0, 'sin errores de JavaScript en la página');

    console.log('PRUEBA DEL AVISO DE PRIVACIDAD: OK');
  } catch (error) {
    if (pagina) {
      fs.mkdirSync(ARTIFACTS, { recursive: true });
      await pagina.screenshot({ path: path.join(ARTIFACTS, 'fallo-privacidad.png'), fullPage: true }).catch(() => {});
      console.error(`Captura del fallo: ${path.join(ARTIFACTS, 'fallo-privacidad.png')}`);
    }
    console.error(error);
    process.exitCode = 1;
  } finally {
    if (navegador) await navegador.close();
  }
})();
