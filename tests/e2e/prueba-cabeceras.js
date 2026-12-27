const { chromium } = require('playwright');

// La web local se sirve por nginx en el stack de Docker: nginx añade las
// cabeceras de `docker/cabeceras.conf` y proxea /api y /health al mismo origen.
// La API se consulta en su puerto para validar sus propias cabeceras.
const WEB = process.env.COMICTECA_WEB ?? `http://localhost:${process.env.COMICTECA_WEB_PORT ?? 5077}`;
const API = process.env.COMICTECA_API ?? `http://localhost:${process.env.COMICTECA_API_PORT ?? 5094}`;

// La web admite configurar la API por appsettings; el valor vacío usa el mismo
// origen, que es como se sirve en el stack local a través de nginx. La prueba
// de cabeceras no inicia sesión ni toca datos.
const CONFIGURACION = {
  ApiBaseUrl: ''
};

let comprobaciones = 0;

function check(condicion, mensaje) {
  if (!condicion) throw new Error(`FALLO: ${mensaje}`);
  comprobaciones++;
  console.log(`ok - ${mensaje}`);
}

function cabecera(respuesta, nombre) {
  const cabeceras = typeof respuesta.headers === 'function'
    ? respuesta.headers()
    : respuesta.headers;
  if (typeof cabeceras.get === 'function') return cabeceras.get(nombre) ?? '';
  const clave = Object.keys(cabeceras).find((k) => k.toLowerCase() === nombre);
  return clave ? cabeceras[clave] : '';
}

function comprobarCabecerasComunes(respuesta, donde, marcoEsperado = 'DENY', camaraEsperada = 'camera=()') {
  check(cabecera(respuesta, 'x-content-type-options') === 'nosniff',
    `${donde}: X-Content-Type-Options nosniff`);
  check(cabecera(respuesta, 'x-frame-options') === marcoEsperado,
    `${donde}: X-Frame-Options ${marcoEsperado}`);
  check(cabecera(respuesta, 'referrer-policy') === 'no-referrer',
    `${donde}: Referrer-Policy no-referrer`);
  const permisos = cabecera(respuesta, 'permissions-policy');
  check(permisos.includes(camaraEsperada) && permisos.includes('geolocation=()'),
    `${donde}: Permissions-Policy ${camaraEsperada === 'camera=(self)' ? 'permite la cámara al propio origen' : 'limita la cámara'} y bloquea la geolocalización`);
  if (camaraEsperada === 'camera=(self)') {
    check(!permisos.includes('camera=()'),
      `${donde}: Permissions-Policy no bloquea la cámara del propio origen`);
  }
}

function comprobarCsp(deLaWeb, respuesta) {
  const csp = cabecera(respuesta, 'content-security-policy');
  check(csp.includes("frame-ancestors 'self'"),
    `${deLaWeb}: CSP frame-ancestors 'self'`);
  check(csp.includes("frame-src 'none'"),
    `${deLaWeb}: CSP frame-src 'none'`);
  check(csp.includes("default-src 'self'"), `${deLaWeb}: CSP default-src 'self'`);
  check(csp.includes("'wasm-unsafe-eval'"), `${deLaWeb}: CSP permite WebAssembly`);
  check(csp.includes("connect-src 'self'"),
    `${deLaWeb}: CSP solo admite conexiones al mismo origen`);
  check(!csp.includes('login.microsoftonline.com'),
    `${deLaWeb}: CSP no abre a proveedores externos`);
  check(!csp.includes('localhost:5094'),
    `${deLaWeb}: CSP no nombra el puerto de la API`);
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

  try {
    await esperarServidor(`${API}/health`);
    await esperarServidor(WEB);

    const html = await fetch(WEB);
    check(html.ok, `la web responde ${html.status}`);
    comprobarCabecerasComunes(html, 'web (HTML)', 'SAMEORIGIN', 'camera=(self)');
    comprobarCsp('web (HTML)', html);
    check(!cabecera(html, 'strict-transport-security'),
      'web (HTTP local): sin HSTS para no fijar el navegador a HTTPS en la red de casa');

    // nginx sustituye el nonce del importmap por petición: se compara el del
    // documento con el de la cabecera, sin necesidad de un navegador.
    const cuerpo = await html.text();
    const nonceHtml = /<script type="importmap"[^>]*nonce="([^"]+)"/.exec(cuerpo)?.[1] ?? '';
    const nonceCabecera = /'nonce-([^']+)'/.exec(cabecera(html, 'content-security-policy'))?.[1] ?? '';
    check(nonceHtml.length > 0, 'el importmap en línea lleva nonce');
    check(nonceHtml === nonceCabecera, 'el nonce del importmap coincide con el de la cabecera CSP');

    // Un recurso real de /_framework/, sacado del propio HTML.
    const recurso = /src="(_framework\/[^"]+\.js)"/.exec(cuerpo)?.[1] ?? '';
    check(recurso.length > 0, 'el HTML referencia un recurso de /_framework/');
    const framework = await fetch(`${WEB}/${recurso}`);
    check(framework.ok, `la web sirve ${recurso}`);
    comprobarCabecerasComunes(framework, 'web (/_framework/)', 'SAMEORIGIN', 'camera=(self)');
    comprobarCsp('web (/_framework/)', framework);

    // El proxy de nginx lleva /health y /api al mismo origen de la web.
    const saludProxy = await fetch(`${WEB}/health`);
    check(saludProxy.ok, `la web reenvía /health a la API (${saludProxy.status})`);

    const api = await fetch(`${API}/api/mi-coleccion`);
    check(api.status === 401, `la API responde ${api.status} sin sesión`);
    comprobarCabecerasComunes(api, 'API');
    check(!cabecera(api, 'strict-transport-security'),
      'API: sin HSTS en HTTP local');
    const cspApi = cabecera(api, 'content-security-policy');
    check(cspApi.includes("default-src 'none'"), 'API: CSP default-src none');
    check(cspApi.includes("frame-ancestors 'none'"), "API: CSP frame-ancestors 'none'");

    // El navegador solo responde a una pregunta que el fetch no puede: si
    // Blazor carga y ejecuta bajo esa CSP sin violaciones.
    navegador = await chromium.launch();
    const pagina = await navegador.newPage({
      viewport: { width: 375, height: 812 }
    });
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

    const violaciones = [];
    const erroresPagina = [];
    pagina.on('console', (mensaje) => {
      if (mensaje.type() !== 'error') return;
      if (/content security policy|refused to/i.test(mensaje.text())) {
        violaciones.push(mensaje.text());
      }
    });
    pagina.on('pageerror', (error) => erroresPagina.push(error.message));

    await pagina.goto(WEB, { waitUntil: 'load' });
    // El arranque de Blazor basta para saber si la CSP lo bloquea: el área de
    // la aplicación deja de estar vacía aunque no haya sesión iniciada.
    await pagina.waitForFunction(
      () => (document.querySelector('#app')?.children.length ?? 0) > 0,
      undefined,
      { timeout: 30000 });
    check(true, 'Blazor arranca y pinta bajo la CSP puesta');

    check(await pagina.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      'sin desbordamiento horizontal a 375 px');
    check(erroresPagina.length === 0,
      `sin excepciones de JavaScript${erroresPagina.length ? `: ${erroresPagina[0]}` : ''}`);
    check(violaciones.length === 0,
      `sin violaciones de CSP${violaciones.length ? `: ${violaciones[0]}` : ''}`);

    console.log(`\n${comprobaciones} comprobaciones correctas`);
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  } finally {
    await navegador?.close();
  }
})();
