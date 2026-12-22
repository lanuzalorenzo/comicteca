'use strict';

// Prueba de extremo a extremo de la app Android en un emulador:
// humo sin sesión, inicio de sesión con el emisor OIDC de prueba, listado y
// paginación, búsqueda y filtro, alta y baja de serie, detalle, diagnóstico,
// cuarentena y cierre de sesión. Lee la pantalla con uiautomator porque la
// actividad lleva FLAG_SECURE y las capturas salen en negro.

const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const https = require('node:https');
const { execFileSync } = require('node:child_process');

const emisor = require('../emisor.json');

const PAQUETE = 'com.lanuzalorenzo.comicteca';
const ADB = process.env.ADB || 'adb';
const SERIAL = process.env.ANDROID_SERIAL || '';
const LOGS = process.env.RUNNER_TEMP || '/tmp';
const CA = process.env.COMICTECA_ANDROID_CA || path.join(LOGS, 'ca-android-e2e.pem');
const API_PORT = process.env.COMICTECA_ANDROID_API_PORT || '5194';
const IDP_PORT = process.env.COMICTECA_ANDROID_IDP_PORT || '5195';
const API = `https://127.0.0.1:${API_PORT}`;
const AUTORIDAD = (() => {
  const url = new URL(emisor.authority);
  url.port = IDP_PORT;
  return url.toString().replace(/\/$/, '');
})();

let comprobaciones = 0;

function check(condicion, mensaje) {
  if (!condicion) {
    throw new Error(`FALLO: ${mensaje}`);
  }
  comprobaciones += 1;
  console.log(`ok - ${mensaje}`);
}

function dormir(ms) {
  return new Promise((resolver) => setTimeout(resolver, ms));
}

function dormirSync(ms) {
  Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
}

function adb(...args) {
  const prefijo = SERIAL ? ['-s', SERIAL] : [];
  return execFileSync(ADB, [...prefijo, ...args], {
    encoding: 'utf8',
    maxBuffer: 16 * 1024 * 1024,
  }).trim();
}

function adbSilencioso(...args) {
  const prefijo = SERIAL ? ['-s', SERIAL] : [];
  execFileSync(ADB, [...prefijo, ...args], {
    encoding: 'utf8',
    maxBuffer: 16 * 1024 * 1024,
    stdio: ['ignore', 'ignore', 'pipe'],
  });
}

function sh(comando) {
  return adb('shell', comando);
}

function decodificarXml(texto) {
  return texto.replace(/&(#x[0-9a-fA-F]+|#[0-9]+|amp|lt|gt|quot|apos);/g, (_, entidad) => {
    if (entidad === 'amp') return '&';
    if (entidad === 'lt') return '<';
    if (entidad === 'gt') return '>';
    if (entidad === 'quot') return '"';
    if (entidad === 'apos') return "'";
    if (entidad.startsWith('#x')) return String.fromCodePoint(parseInt(entidad.slice(2), 16));
    return String.fromCodePoint(parseInt(entidad.slice(1), 10));
  });
}

function parsearXml(xml) {
  const nodos = [];
  const etiquetas = xml.match(/<node\b[^>]*>/g) ?? [];
  for (const etiqueta of etiquetas) {
    const atributos = {};
    for (const coincidencia of etiqueta.matchAll(/([\w:-]+)="([^"]*)"/g)) {
      atributos[coincidencia[1]] = decodificarXml(coincidencia[2]);
    }
    const limites = /\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]/.exec(atributos.bounds ?? '');
    if (!limites) continue;
    const [x1, y1, x2, y2] = limites.slice(1).map(Number);
    nodos.push({
      text: atributos.text ?? '',
      desc: atributos['content-desc'] ?? '',
      id: atributos['resource-id'] ?? '',
      cls: atributos.class ?? '',
      package: atributos.package ?? '',
      enabled: atributos.enabled === 'true',
      clickable: atributos.clickable === 'true',
      x1,
      y1,
      x2,
      y2,
      cx: Math.round((x1 + x2) / 2),
      cy: Math.round((y1 + y2) / 2),
    });
  }
  return nodos;
}

function volcar() {
  for (let intento = 0; intento < 4; intento += 1) {
    try {
      adbSilencioso('shell', 'uiautomator dump /data/local/tmp/comicteca-e2e.xml');
      const xml = adb('exec-out', 'cat /data/local/tmp/comicteca-e2e.xml');
      if (xml.includes('<hierarchy')) {
        return parsearXml(xml);
      }
    } catch {
      // El volcado falla si la interfaz está en transición; se reintenta.
    }
    dormirSync(400);
  }
  throw new Error('No se pudo volcar la jerarquía de accesibilidad');
}

function resumen(nodos) {
  const textos = new Set();
  for (const nodo of nodos) {
    if (nodo.text) textos.add(nodo.text);
    if (nodo.desc) textos.add(`[${nodo.desc}]`);
  }
  return [...textos].slice(0, 35).join(' | ');
}

function esperar(predicado, descripcion, timeout = 30000) {
  const fin = Date.now() + timeout;
  let ultimos = [];
  while (Date.now() < fin) {
    ultimos = volcar();
    const resultado = predicado(ultimos);
    if (resultado) return resultado;
    dormirSync(500);
  }
  throw new Error(`No se encontró ${descripcion}. Visibles: ${resumen(ultimos)}`);
}

function nodoConTexto(nodos, texto, exacto = true) {
  return nodos.find((nodo) => (exacto ? nodo.text === texto : nodo.text.includes(texto)));
}

function nodoConDesc(nodos, descripcion) {
  return nodos.find((nodo) => nodo.desc === descripcion);
}

function esperarTexto(texto, timeout = 30000) {
  return esperar((nodos) => nodoConTexto(nodos, texto), `el texto «${texto}»`, timeout);
}

function esperarTextoQueContenga(fragmento, timeout = 30000) {
  return esperar((nodos) => nodoConTexto(nodos, fragmento, false), `un texto que contenga «${fragmento}»`, timeout);
}

function esperarDesc(descripcion, timeout = 30000) {
  return esperar((nodos) => nodoConDesc(nodos, descripcion), `el nodo con descripción «${descripcion}»`, timeout);
}

function esperarSinTexto(texto, timeout = 30000) {
  return esperar((nodos) => !nodoConTexto(nodos, texto), `que desaparezca «${texto}»`, timeout);
}

function pulsar(nodo) {
  if (!nodo) throw new Error('Se intentó pulsar un nodo inexistente');
  if (!nodo.enabled) throw new Error(`El nodo «${nodo.text || nodo.desc}» está deshabilitado`);
  adb('shell', 'input', 'tap', String(nodo.cx), String(nodo.cy));
  dormirSync(450);
}

function pulsarTexto(texto, timeout = 30000) {
  pulsar(esperarTexto(texto, timeout));
}

function pulsarDesc(descripcion, timeout = 30000) {
  pulsar(esperarDesc(descripcion, timeout));
}

function dimensiones() {
  const salida = sh('wm size');
  const coincidencia = /(\d+)x(\d+)/.exec(salida);
  if (!coincidencia) return { ancho: 1080, alto: 2400 };
  return { ancho: Number(coincidencia[1]), alto: Number(coincidencia[2]) };
}

const PANTALLA = dimensiones();

function deslizar(haciaAbajoContenido) {
  const x = Math.round(PANTALLA.ancho / 2);
  const desde = Math.round(PANTALLA.alto * (haciaAbajoContenido ? 0.72 : 0.30));
  const hasta = Math.round(PANTALLA.alto * (haciaAbajoContenido ? 0.28 : 0.72));
  adb('shell', 'input', 'swipe', String(x), String(desde), String(x), String(hasta), '350');
  dormirSync(450);
}

function buscarDesplazando(predicado, descripcion, maximo = 14) {
  for (let intento = 0; intento < maximo; intento += 1) {
    const nodos = volcar();
    const resultado = predicado(nodos);
    if (resultado) return resultado;
    deslizar(true);
  }
  const nodos = volcar();
  const resultado = predicado(nodos);
  if (resultado) return resultado;
  throw new Error(`No se encontró ${descripcion} tras desplazar. Visibles: ${resumen(nodos)}`);
}

function subirAlPrincipio() {
  for (let intento = 0; intento < 6; intento += 1) {
    deslizar(false);
  }
}

function ocultarTeclado() {
  const estado = adb('shell', 'dumpsys', 'input_method');
  if (/mInputShown=true/.test(estado)) {
    adb('shell', 'input', 'keyevent', '4');
    dormirSync(350);
  }
}

function codificarTextoAdb(texto) {
  return texto.replace(/ /g, '%s');
}

function depurar(mensaje) {
  if (process.env.COMICTECA_ANDROID_DEBUG === '1') {
    console.error(`[depurar] ${mensaje}`);
  }
}

function escribirEn(descripcion, texto, { limpiar = false } = {}) {
  const nodo = esperarDesc(descripcion);
  depurar(`campo ${descripcion} en ${nodo.cx},${nodo.cy}`);
  pulsar(nodo);
  dormirSync(500);
  if (limpiar) {
    adb('shell', 'input', 'keyevent', '123');
    const borrados = Array.from({ length: Math.max(texto.length + 6, 12) }, () => '67').join(' ');
    adb('shell', `input keyevent ${borrados}`);
    dormirSync(250);
  }
  adb('shell', 'input', 'text', codificarTextoAdb(texto));
  dormirSync(350);
  depurar(`tras escribir: ${resumen(volcar())}`);
  ocultarTeclado();
  dormirSync(350);
  depurar(`tras ocultar teclado: ${resumen(volcar())}`);
}

function limpiarCampo(descripcion, longitud) {
  const nodo = esperarDesc(descripcion);
  pulsar(nodo);
  dormirSync(500);
  adb('shell', 'input', 'keyevent', '123');
  const borrados = Array.from({ length: Math.max(longitud + 6, 12) }, () => '67').join(' ');
  adb('shell', `input keyevent ${borrados}`);
  dormirSync(350);
  ocultarTeclado();
  dormirSync(350);
}

async function peticionHttps({ metodo = 'GET', url, cabeceras = {}, cuerpo }) {
  return new Promise((resolver, rechazar) => {
    const destino = new URL(url);
    const opciones = {
      hostname: destino.hostname,
      port: destino.port || 443,
      path: `${destino.pathname}${destino.search}`,
      method: metodo,
      headers: cabeceras,
      ca: fs.readFileSync(CA),
    };
    if (cuerpo !== undefined) {
      opciones.headers['content-length'] = Buffer.byteLength(cuerpo);
    }
    const peticion = https.request(opciones, (respuesta) => {
      let datos = '';
      respuesta.setEncoding('utf8');
      respuesta.on('data', (trozo) => { datos += trozo; });
      respuesta.on('end', () => {
        let json = null;
        try {
          json = JSON.parse(datos);
        } catch {
          // Respuesta sin JSON (por ejemplo un 302).
        }
        resolver({ estado: respuesta.statusCode, cabeceras: respuesta.headers, json, texto: datos });
      });
    });
    peticion.on('error', rechazar);
    if (cuerpo !== undefined) peticion.write(cuerpo);
    peticion.end();
  });
}

async function obtenerToken() {
  const verificador = crypto.randomBytes(32).toString('base64url');
  const reto = crypto.createHash('sha256').update(verificador).digest('base64url');
  const redireccion = `msal${emisor.clientIdAndroid}://auth`;
  const parametros = new URLSearchParams({
    client_id: emisor.clientIdAndroid,
    response_type: 'code',
    redirect_uri: redireccion,
    response_mode: 'query',
    scope: `openid profile ${emisor.scope}`,
    state: 'e2e-android',
    nonce: 'e2e-android',
    code_challenge: reto,
    code_challenge_method: 'S256',
  });
  const autorizacion = await peticionHttps({
    url: `${AUTORIDAD}/oauth2/v2.0/authorize?${parametros.toString()}`,
  });
  check(autorizacion.estado === 302, 'el emisor de prueba responde con redirección al código');
  const destino = new URL(autorizacion.cabeceras.location);
  const codigo = destino.searchParams.get('code');
  check(Boolean(codigo), 'el emisor devuelve un código de autorización');

  const formulario = new URLSearchParams({
    client_id: emisor.clientIdAndroid,
    grant_type: 'authorization_code',
    code: codigo,
    redirect_uri: redireccion,
    code_verifier: verificador,
  }).toString();
  const canje = await peticionHttps({
    metodo: 'POST',
    url: `${AUTORIDAD}/oauth2/v2.0/token`,
    cabeceras: { 'content-type': 'application/x-www-form-urlencoded' },
    cuerpo: formulario,
  });
  check(canje.estado === 200 && Boolean(canje.json?.access_token), 'el canje PKCE devuelve un token de acceso');
  return canje.json.access_token;
}

async function api(token, metodo, ruta, cuerpo) {
  const cabeceras = { authorization: `Bearer ${token}` };
  let texto;
  if (cuerpo !== undefined) {
    cabeceras['content-type'] = 'application/json';
    texto = JSON.stringify(cuerpo);
  }
  const respuesta = await peticionHttps({
    metodo,
    url: `${API}${ruta}`,
    cabeceras,
    cuerpo: texto,
  });
  if (respuesta.estado < 200 || respuesta.estado >= 300) {
    throw new Error(`La API respondió ${respuesta.estado} a ${metodo} ${ruta}: ${respuesta.texto}`);
  }
  return respuesta.json;
}

function lanzarApp() {
  adbSilencioso('shell', 'am', 'force-stop', PAQUETE);
  for (let intento = 0; intento < 5; intento += 1) {
    try {
      adbSilencioso('shell', 'monkey', '-p', PAQUETE, '-c', 'android.intent.category.LAUNCHER', '1');
      break;
    } catch (error) {
      if (intento === 4) throw error;
      dormirSync(2000);
    }
  }
  dormirSync(1500);
}

function prepararEntorno() {
  adb('wait-for-device');
  adbSilencioso('shell', 'input', 'keyevent', 'KEYCODE_WAKEUP');
  adbSilencioso('shell', 'wm', 'dismiss-keyguard');
  adbSilencioso('shell', 'am', 'force-stop', PAQUETE);
  adbSilencioso('shell', 'am', 'force-stop', 'com.android.chrome');
  adbSilencioso('shell', 'pm', 'clear', PAQUETE);
  if (process.env.COMICTECA_ANDROID_LIMPIAR_CHROME === '1') {
    adbSilencioso('shell', 'pm', 'clear', 'com.android.chrome');
  }
  // Solo en el emulador de prueba: Chrome ignora el certificado efímero del
  // emisor local. La app no cambia su configuración de seguridad y en
  // producción no existe este archivo.
  adbSilencioso(
    'shell',
    'echo "chrome --ignore-certificate-errors" > /data/local/tmp/chrome-command-line; chmod 644 /data/local/tmp/chrome-command-line',
  );
}

async function iniciarSesion() {
  pulsarTexto('Iniciar sesión');
  const botonesPrimerArranque = [
    'Use without an account',
    'Usar sin una cuenta',
    'Accept & continue',
    'Aceptar y continuar',
    'No thanks',
    'No, gracias',
    'Got it',
    'Entendido',
  ];
  const fin = Date.now() + 120000;
  while (Date.now() < fin) {
    const nodos = volcar();
    if (nodos.some((nodo) => nodo.package === PAQUETE && nodo.text === emisor.usuario)) {
      return;
    }
    const error = nodos.find((nodo) => nodo.text.startsWith('No se pudo iniciar sesión'));
    if (error) {
      throw new Error(`El inicio de sesión falló: ${error.text}`);
    }
    if (nodos.some((nodo) => nodo.package === 'com.android.chrome')) {
      const boton = nodos.find((nodo) => botonesPrimerArranque.includes(nodo.text)
        || botonesPrimerArranque.includes(nodo.desc));
      if (boton) {
        pulsar(boton);
        await dormir(1500);
        continue;
      }
    }
    await dormir(1000);
  }
  const nodos = volcar();
  throw new Error(`La sesión no terminó de abrirse. Visibles: ${resumen(nodos)}`);
}

async function main() {
  if (!fs.existsSync(CA)) {
    throw new Error(`Falta la CA de la prueba en ${CA}`);
  }

  prepararEntorno();
  lanzarApp();

  // 1. Humo sin sesión.
  await esperarTexto('Inicia sesión para ver la colección.');
  check(Boolean(nodoConTexto(volcar(), 'Iniciar sesión')), 'sin sesión la app ofrece Iniciar sesión');
  check(!nodoConTexto(volcar(), 'Sin conexión con la API.', false),
    'sin sesión la app no muestra el aviso de conexión con la API');
  check(!nodoConTexto(volcar(), 'No se pudo iniciar sesión', false),
    'sin sesión no hay error de inicio de sesión');

  // 2. Inicio de sesión con el emisor OIDC de prueba.
  await iniciarSesion();
  await esperarTexto('Cerrar sesión', 30000);
  await esperarTexto('30 series · 30 tomos', 30000);
  check(nodoConTexto(volcar(), emisor.usuario), 'la cabecera muestra la cuenta de prueba');
  check(nodoConTexto(volcar(), 'Zeta E2E 01'), 'el listado muestra la colección cargada');

  // 3. Paginación de 24 en 24.
  const pie1 = await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Página 1 de 2', false),
    'el pie de la página 1',
  );
  check(pie1.text.includes('1–24 de 30'), `el pie indica el rango de la página 1 (${pie1.text})`);
  let anterior = await esperarTexto('Anterior');
  let siguiente = await esperarTexto('Siguiente');
  check(!anterior.enabled, 'en la primera página Anterior está deshabilitado');
  check(siguiente.enabled, 'con dos páginas Siguiente está habilitado');
  pulsar(siguiente);
  const pie2 = await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Página 2 de 2', false),
    'el pie de la página 2',
  );
  check(pie2.text.includes('25–30 de 30'), `el pie indica el rango de la página 2 (${pie2.text})`);
  anterior = await esperarTexto('Anterior');
  siguiente = await esperarTexto('Siguiente');
  check(anterior.enabled, 'en la página 2 Anterior está habilitado');
  check(!siguiente.enabled, 'en la última página Siguiente está deshabilitado');
  subirAlPrincipio();
  const primeraPaginaDos = await esperarTextoQueContenga('Zeta E2E 25', 15000);
  check(Boolean(primeraPaginaDos), 'la página 2 muestra las series restantes');
  check(!nodoConTexto(volcar(), 'Zeta E2E 01'), 'la página 2 ya no muestra la primera serie');
  pulsar(await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Anterior'), 'Anterior en la página 2'));
  await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Página 1 de 2', false), 'el pie de la página 1');
  anterior = await esperarTexto('Anterior');
  siguiente = await esperarTexto('Siguiente');
  check(!anterior.enabled, 'al volver a la página 1 Anterior se deshabilita');
  check(siguiente.enabled, 'al volver a la página 1 Siguiente se habilita');
  subirAlPrincipio();

  // 4. Búsqueda y filtro por editorial.
  await escribirEn('Buscar por serie o editorial', 'Zeta E2E 01');
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–1 de 1', false),
    'el pie con un solo resultado', 6);
  check(nodoConTexto(volcar(), 'Zeta E2E 01'), 'la búsqueda deja la serie buscada');
  check(!nodoConTexto(volcar(), 'Zeta E2E 02'), 'la búsqueda retira las demás series');
  limpiarCampo('Buscar por serie o editorial', 'Zeta E2E 01'.length);
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–24 de 30', false),
    'el pie de la colección completa', 6);

  subirAlPrincipio();
  const selector = await esperarTexto('Todas las editoriales', 15000);
  pulsar(selector);
  await esperarTexto('Editorial E2E Beta', 15000);
  pulsarTexto('Editorial E2E Beta');
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–10 de 10', false),
    'el pie filtrado por editorial', 8);
  subirAlPrincipio();
  check(nodoConTexto(volcar(), 'Zeta E2E 11'), 'el filtro por editorial muestra las series de esa editorial');
  check(!nodoConTexto(volcar(), 'Zeta E2E 01'), 'el filtro por editorial retira las de otras editoriales');
  pulsar(await esperarTexto('Editorial E2E Beta', 15000));
  await esperarTexto('Todas las editoriales', 15000);
  pulsarTexto('Todas las editoriales');
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–24 de 30', false),
    'el pie de la colección completa tras quitar el filtro', 8);

  // 5. Alta, detalle y baja de serie.
  const titulo = `Serie E2E Android ${Date.now()}`;
  const editorial = 'Editorial E2E Android';
  subirAlPrincipio();
  await escribirEn('Título de la serie', titulo);
  await escribirEn('Editorial', editorial);
  pulsarTexto('Añadir serie');
  await esperarTexto('31 series · 30 tomos', 30000);
  await escribirEn('Buscar por serie o editorial', titulo);
  await esperarTexto(titulo, 30000);
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–1 de 1', false),
    'el pie con la serie nueva', 6);
  check(nodoConTexto(volcar(), editorial), 'la serie nueva aparece con su editorial');
  pulsar(await esperarTexto(titulo));
  await esperarTexto('Borrar serie', 30000);
  check(nodoConTexto(volcar(), titulo), 'el detalle muestra el título de la serie');
  check(nodoConTexto(volcar(), editorial), 'el detalle muestra la editorial de la serie');
  check(nodoConTexto(volcar(), 'El alta de tomos se hará desde la Biblioteca.'),
    'el detalle mantiene el aviso de Biblioteca sin alta libre');
  check(nodoConTexto(volcar(), 'Todavía no hay tomos en esta serie.'),
    'la serie nueva no tiene tomos');
  check(!nodoConTexto(volcar(), 'Añadir tomo', false), 'el detalle no ofrece alta libre de tomos');

  pulsarTexto('Borrar serie');
  await esperarTexto('¿Borrar la serie y sus tomos?', 15000);
  pulsarTexto('Cancelar');
  await esperarTexto('Borrar serie', 15000);
  check(nodoConTexto(volcar(), titulo), 'cancelar la confirmación conserva la serie');

  pulsarTexto('Borrar serie');
  await esperarTexto('¿Borrar la serie y sus tomos?', 15000);
  pulsarTexto('Sí, borrar');
  await esperarTextoQueContenga('Ninguna serie coincide con', 30000);
  check(!nodoConTexto(volcar(), titulo), 'la serie borrada desaparece del listado filtrado');
  limpiarCampo('Buscar por serie o editorial', titulo.length);
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–24 de 30', false),
    'el pie de la colección completa tras borrar', 8);

  // 6. Diagnóstico local.
  subirAlPrincipio();
  pulsarTexto('Diagnóstico');
  await esperarTexto('La API responde', 30000);
  const nodosDiagnostico = volcar();
  check(nodoConTexto(nodosDiagnostico, 'Diagnóstico'), 'el diagnóstico se abre desde el listado');
  check(nodoConTexto(nodosDiagnostico, 'Sana'), 'el diagnóstico muestra la API sana');
  check(nodoConTexto(nodosDiagnostico, API), `el diagnóstico muestra la base de la API (${API})`);
  check(nodosDiagnostico.some((nodo) => /^Comicteca \d+\.\d+/.test(nodo.text)),
    'el diagnóstico muestra la versión de la app');
  check(nodosDiagnostico.some((nodo) => /^\d+ ms$/.test(nodo.text)),
    'el diagnóstico muestra la latencia');
  check(nodoConTexto(nodosDiagnostico, 'Token'),
    'el diagnóstico muestra la caducidad del token');
  check(nodosDiagnostico.some((nodo) => /^\d{4}-\d{2}-\d{2} \d{2}:\d{2} UTC$/.test(nodo.text)),
    'la caducidad del token se muestra como fecha UTC');
  check(!nodosDiagnostico.some((nodo) => nodo.text.includes('eyJ')),
    'el diagnóstico no muestra el token');
  pulsarTexto('Comprobar ahora');
  await esperarTexto('La API responde', 30000);
  check(nodoConTexto(volcar(), 'Sana'), 'Comprobar ahora mantiene la API sana');
  pulsarTexto('← Volver');
  await esperarTexto('Nueva serie', 30000);

  // 7. Cuarentena: se siembra una fila sin conciliar por la API.
  const token = await obtenerToken();
  const seriesAntes = await api(token, 'GET', '/api/series');
  const bibliotecaAntes = await api(token, 'GET', '/api/biblioteca/fichas');
  const tituloCuarentena = `Serie Cuarentena Android ${Date.now()}`;
  const editorialCuarentena = 'Editorial Cuarentena Android';
  const codigoCuarentena = '9780306406157';
  const csv = `Serie,Editorial,Numero,Edicion,Codigo\n${tituloCuarentena},${editorialCuarentena},7,Integral,${codigoCuarentena}\n`;
  const conciliacion = await api(token, 'POST', '/api/conciliacion', { csv });
  check(conciliacion.aplicada && conciliacion.sinConciliar >= 1 && conciliacion.nuevasEnCuarentena >= 1,
    'la API guarda la fila sin conciliar en cuarentena');
  const filasApi = await api(token, 'GET', '/api/cuarentena');
  const filaApi = filasApi.find((fila) => fila.serie === tituloCuarentena);
  check(Boolean(filaApi)
    && filaApi.marca === 'sin conciliar'
    && filaApi.editorial === editorialCuarentena
    && filaApi.numero === 7
    && filaApi.edicion === 'Integral'
    && filaApi.codigo === codigoCuarentena,
  'la API devuelve la fila de cuarentena con sus datos');
  const seriesDespues = await api(token, 'GET', '/api/series');
  const bibliotecaDespues = await api(token, 'GET', '/api/biblioteca/fichas');
  check(seriesDespues.total === seriesAntes.total, 'la cuarentena no altera el recuento de la colección');
  check(bibliotecaDespues.total === bibliotecaAntes.total,
    'la cuarentena no altera el recuento de la Biblioteca');

  const resumenCuarentena = filasApi.length === 1
    ? '1 fila sin conciliar'
    : `${filasApi.length} filas sin conciliar`;

  subirAlPrincipio();
  pulsarTexto('Cuarentena');
  await esperarTexto(resumenCuarentena, 30000);
  const nodosCuarentena = volcar();
  check(nodoConTexto(nodosCuarentena, 'Cuarentena'), 'la cuarentena se abre desde el listado');
  check(nodoConTexto(nodosCuarentena, 'Filas sin conciliar, en solo lectura.'),
    'la cuarentena declara la solo lectura');
  check(nodoConTexto(nodosCuarentena, 'sin conciliar'), 'la fila se marca como sin conciliar');
  check(nodoConTexto(nodosCuarentena, tituloCuarentena), 'la fila de cuarentena muestra su serie');
  check(nodoConTexto(nodosCuarentena, `${editorialCuarentena} · N.º 7 · Integral`),
    'la fila de cuarentena muestra editorial, número y edición');
  check(nodoConTexto(nodosCuarentena, `Código: ${codigoCuarentena}`),
    'la fila de cuarentena muestra su código EAN/ISBN');
  check(!nodosCuarentena.some((nodo) => ['Borrar', 'Borrar serie', 'Añadir serie', 'Editar', 'Enlazar']
    .includes(nodo.text)), 'la cuarentena no ofrece acciones de escritura');
  pulsarTexto('← Colección');
  await esperarTexto('Nueva serie', 30000);
  await esperarTexto('30 series · 30 tomos', 30000);

  // 8. Cierre de sesión.
  subirAlPrincipio();
  pulsarTexto('Cerrar sesión');
  await esperarTexto('Inicia sesión para ver la colección.', 30000);
  const nodosFinal = volcar();
  check(nodoConTexto(nodosFinal, 'Iniciar sesión'), 'el cierre de sesión vuelve al estado sin sesión');
  check(!nodoConTexto(nodosFinal, 'Cerrar sesión'), 'el cierre de sesión retira la cabecera con sesión');
  check(!nodoConTexto(nodosFinal, '30 series · 30 tomos', false),
    'el cierre de sesión deja de mostrar la colección');
  const actividad = adb('shell', 'dumpsys', 'activity', 'activities');
  check(/topResumedActivity=.*com\.lanuzalorenzo\.comicteca/.test(actividad),
    'el cierre de sesión no rebota al navegador');

  console.log(`E2E Android completada: ${comprobaciones} comprobaciones.`);
}

main().catch((error) => {
  try {
    const nodos = volcar();
    console.error(`Pantalla en el fallo: ${resumen(nodos)}`);
    const articulos = process.env.RUNNER_TEMP || '/tmp';
    fs.writeFileSync(path.join(articulos, 'android-e2e-fallo.xml'),
      `<?xml version="1.0"?>\n<textos>${resumen(nodos)}</textos>\n`);
  } catch {
    // Si ni siquiera se puede volcar, se conserva el error original.
  }
  console.error(error.stack || String(error));
  process.exit(1);
});
