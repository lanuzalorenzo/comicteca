'use strict';

// Prueba de extremo a extremo de la app Android en un emulador:
// humo sin sesión, inicio de sesión con la clave local de prueba, «Mi
// colección» con paginación, búsqueda por código y estados Tengo/Leído,
// detalle de obra, Catálogo, diagnóstico, cuarentena y cierre de sesión. Lee
// la pantalla con uiautomator porque la actividad lleva FLAG_SECURE y las
// capturas salen en negro.

const fs = require('node:fs');
const path = require('node:path');
const { execFileSync } = require('node:child_process');

const PAQUETE = 'com.lanuzalorenzo.comicteca';
const ADB = process.env.ADB || 'adb';
const SERIAL = process.env.ANDROID_SERIAL || '';
const API_PORT = process.env.COMICTECA_ANDROID_API_PORT || '5194';
const CLAVE = process.env.COMICTECA_ANDROID_CLAVE || 'clave-android-e2e';
const USUARIO = 'propietario';
const API = `http://127.0.0.1:${API_PORT}`;
const LOGS = process.env.RUNNER_TEMP || '/tmp';

let comprobaciones = 0;
let ultimoXml = '';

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

function adbConTimeout(ms, ...args) {
  const prefijo = SERIAL ? ['-s', SERIAL] : [];
  return execFileSync(ADB, [...prefijo, ...args], {
    encoding: 'utf8',
    maxBuffer: 16 * 1024 * 1024,
    timeout: ms,
    killSignal: 'SIGKILL',
  }).trim();
}

function adb(...args) {
  return adbConTimeout(30000, ...args);
}

function adbSilenciosoConTimeout(ms, ...args) {
  const prefijo = SERIAL ? ['-s', SERIAL] : [];
  execFileSync(ADB, [...prefijo, ...args], {
    encoding: 'utf8',
    maxBuffer: 16 * 1024 * 1024,
    timeout: ms,
    killSignal: 'SIGKILL',
    stdio: ['ignore', 'ignore', 'pipe'],
  });
}

function adbSilencioso(...args) {
  adbSilenciosoConTimeout(30000, ...args);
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
    if (x2 <= x1 || y2 <= y1) continue;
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
      adbSilenciosoConTimeout(12000, 'shell', 'uiautomator dump /data/local/tmp/comicteca-e2e.xml');
      const xml = adbConTimeout(12000, 'exec-out', 'cat /data/local/tmp/comicteca-e2e.xml');
      if (xml.includes('<hierarchy')) {
        ultimoXml = xml;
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

function nodoDeCuenta(nodos) {
  return nodos.find((nodo) => nodo.text === USUARIO
    || nodo.desc === `Cuenta de ${USUARIO}`);
}

function esperarCuentaEnCabecera(timeout = 30000) {
  return esperar(
    (nodos) => nodoDeCuenta(nodos),
    `la cuenta ${USUARIO} en la cabecera`,
    timeout,
  );
}

// El menú de cuenta es un panel superpuesto: se abre con el botón de la
// cabecera y se cierra con atrás. Sin sesión no existe el botón.
function abrirMenuCuenta() {
  if (nodoConTexto(volcar(), 'Cerrar sesión')) return;
  const boton = esperar((nodos) => {
    const nodo = nodoDeCuenta(nodos);
    return nodo && nodo.enabled ? nodo : null;
  }, 'el botón de la cuenta en la cabecera');
  pulsar(boton);
  esperarTexto('Cerrar sesión', 15000);
}

function cerrarMenuCuenta() {
  adb('shell', 'input', 'keyevent', '4');
  esperarSinTexto('Cerrar sesión', 15000);
}

// En Mi colección los filtros viven en un panel plegable tras el botón
// «Filtros»; una vez abierto se conserva en la página al volver de un detalle.
let filtrosAbiertos = false;

function abrirPanelFiltros() {
  if (filtrosAbiertos) return;
  const boton = buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Filtros'),
    'el botón Filtros',
    8,
  );
  pulsar(boton);
  filtrosAbiertos = true;
  buscarDesplazando(
    (nodos) => nodoConDesc(nodos, 'Buscar por título o editorial'),
    'el campo de filtro por título o editorial',
    10,
  );
}

function asegurarCampoFiltro() {
  abrirPanelFiltros();
  buscarDesplazando(
    (nodos) => nodoConDesc(nodos, 'Buscar por título o editorial'),
    'el campo de filtro por título o editorial',
    10,
  );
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
    console.error(`[depurar] ${redactar(mensaje)}`);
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

async function peticionHttp({ metodo = 'GET', url, cabeceras = {}, cuerpo }) {
  // Las esperas de la prueba bloquean el bucle de eventos con adb síncrono;
  // sin cerrar cada conexión, Node puede reutilizar un socket que Kestrel ya
  // cerró por inactividad y la petición falla con UND_ERR_SOCKET.
  const respuesta = await fetch(url, {
    method: metodo,
    headers: { ...cabeceras, connection: 'close' },
    body: cuerpo,
  });
  const texto = await respuesta.text();
  let json = null;
  try {
    json = JSON.parse(texto);
  } catch {
    // Respuesta sin JSON (por ejemplo un error en texto plano).
  }
  return { estado: respuesta.status, cabeceras: respuesta.headers, json, texto };
}

async function api(token, metodo, ruta, cuerpo) {
  const cabeceras = { authorization: `Bearer ${token}` };
  let texto;
  if (cuerpo !== undefined) {
    cabeceras['content-type'] = 'application/json';
    texto = JSON.stringify(cuerpo);
  }
  const respuesta = await peticionHttp({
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

async function esperarApi(descripcion, consulta, timeout = 20000) {
  const fin = Date.now() + timeout;
  let ultimoError = null;
  while (Date.now() < fin) {
    try {
      const resultado = await consulta();
      if (resultado) return resultado;
      ultimoError = null;
    } catch (error) {
      ultimoError = error;
    }
    await dormir(300);
  }
  throw new Error(`No se cumplió en la API: ${descripcion}${ultimoError ? ` (${ultimoError.message})` : ''}`);
}

function esperarBotonHabilitado(texto, timeout = 15000) {
  return esperar((nodos) => {
    const nodo = nodoConTexto(nodos, texto);
    return nodo && nodo.enabled ? nodo : null;
  }, `el botón «${texto}» habilitado`, timeout);
}

function calcularEan13(base12) {
  const digitos = String(base12).replace(/\D/g, '').padStart(12, '0').slice(0, 12);
  let suma = 0;
  for (let posicion = 0; posicion < 12; posicion += 1) {
    const digito = Number(digitos[posicion]);
    suma += posicion % 2 === 0 ? digito : digito * 3;
  }
  return `${digitos}${(10 - (suma % 10)) % 10}`;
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
  adbSilencioso('shell', 'settings', 'put', 'system', 'screen_off_timeout', '2147483647');
  adbSilencioso('shell', 'svc', 'power', 'stayon', 'true');
  adbSilencioso('shell', 'am', 'force-stop', PAQUETE);
  adbSilencioso('shell', 'pm', 'clear', PAQUETE);
}

async function iniciarSesion() {
  const maxIntentos = 2;
  const despertar = () => {
    adbSilencioso('shell', 'input', 'keyevent', 'KEYCODE_WAKEUP');
    adbSilencioso('shell', 'wm', 'dismiss-keyguard');
  };
  let ultimoError = null;

  for (let intento = 1; intento <= maxIntentos; intento += 1) {
    try {
      if (intento > 1) {
        console.error(`[e2e] reintentando el inicio de sesión (${intento}/${maxIntentos})`);
        lanzarApp();
        const estado = await esperar((nodos) => {
          if (nodoDeCuenta(nodos)) return 'sesion';
          if (nodoConTexto(nodos, 'Inicia sesión para ver tu colección.')) return 'sin-sesion';
          return null;
        }, 'la pantalla inicial tras relanzar la app', 30000);
        if (estado === 'sesion') return;
      }

      despertar();
      let boton = nodoConTexto(volcar(), 'Iniciar sesión');
      if (!boton || !boton.enabled) {
        boton = esperarBotonHabilitado('Iniciar sesión', 15000);
      }
      let formularioAbierto = false;
      for (let toques = 1; toques <= 3 && !formularioAbierto; toques += 1) {
        pulsar(boton);
        try {
          await esperarDesc('Clave de acceso local', toques === 1 ? 15000 : 8000);
          formularioAbierto = true;
        } catch (error) {
          if (toques === 3) throw error;
          console.error(`[e2e] el formulario de clave no apareció tras el toque ${toques}; se reintenta`);
          despertar();
          boton = esperarBotonHabilitado('Iniciar sesión', 8000);
        }
      }

      escribirEn('Clave de acceso local', CLAVE);
      pulsar(esperarBotonHabilitado('Entrar', 15000));
      await esperar((nodos) => {
        if (nodoDeCuenta(nodos)) return nodoDeCuenta(nodos);
        const error = nodos.find((nodo) => nodo.text.startsWith('No se pudo guardar la clave')
          || nodo.text.startsWith('La clave local no es válida')
          || nodo.text === 'Escribe la clave de acceso.');
        if (error) throw new Error(`El inicio de sesión falló: ${error.text}`);
        return null;
      }, `la cuenta ${USUARIO} en la cabecera`, 30000);
      return;
    } catch (error) {
      ultimoError = error;
      console.error(redactar(`[e2e] intento de inicio de sesión ${intento}/${maxIntentos} falló: ${error.message}`));
      if (intento === maxIntentos) throw error;
      try {
        if (nodoDeCuenta(volcar())) return;
      } catch {
        // Si no se puede volcar, el siguiente intento relanza la app.
      }
    }
  }
  throw ultimoError || new Error('No se terminó el inicio de sesión.');
}

function redactar(texto) {
  let limpio = String(texto)
    .replace(/(authorization\s*[:=]\s*"?bearer\s+)[^\s"]+/gi, '$1[redactado]');
  if (CLAVE) {
    limpio = limpio.split(CLAVE).join('[clave-redactada]');
  }
  return limpio;
}

function escaparXml(texto) {
  return texto
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&apos;');
}

function guardarArchivo(nombre, contenido) {
  try {
    fs.writeFileSync(path.join(LOGS, nombre), redactar(contenido));
  } catch (error) {
    console.error(`No se pudo escribir ${nombre}: ${error.message}`);
  }
}

function recortarLogcat(texto) {
  const filtro = /comicteca|Comicteca|ActivityTaskManager|ActivityManager|WindowManager|AndroidRuntime|FATAL EXCEPTION|monkey|InputMethod|SecureStorage/;
  const lineas = texto.split('\n').filter((linea) => filtro.test(linea)).slice(-3000);
  return `${lineas.join('\n')}\n`;
}

function diagAdb(argumentos, { filtro, maximo = 200, timeout = 15000 } = {}) {
  try {
    const salida = adbConTimeout(timeout, 'shell', ...argumentos);
    const lineas = salida.split('\n');
    const filtradas = filtro ? lineas.filter((linea) => filtro.test(linea)) : lineas;
    return filtradas.slice(0, maximo).join('\n');
  } catch (error) {
    return `No se pudo consultar ${argumentos.join(' ')}: ${error.message}`;
  }
}

function recopilarDiagnostico() {
  if (ultimoXml) {
    guardarArchivo('android-e2e-ui.xml', ultimoXml);
  }
  const actividad = [
    '== dumpsys activity activities ==',
    diagAdb(['dumpsys', 'activity', 'activities'], { maximo: 400 }),
    '',
    '== dumpsys window windows ==',
    diagAdb(['dumpsys', 'window', 'windows'], { maximo: 400 }),
  ].join('\n');
  guardarArchivo('android-e2e-actividad.txt', `${actividad}\n`);
  const dispositivo = [
    `Fecha: ${new Date().toISOString()}`,
    '== wm size ==',
    diagAdb(['wm', 'size'], { timeout: 10000 }),
    '== wm density ==',
    diagAdb(['wm', 'density'], { timeout: 10000 }),
    '== screen_off_timeout ==',
    diagAdb(['settings', 'get', 'system', 'screen_off_timeout'], { timeout: 10000 }),
    '== dumpsys power ==',
    diagAdb(['dumpsys', 'power'], {
      filtro: /mWakefulness|mStayOn|mScreen|mHolding|mIsPowered|mPlugType/,
      maximo: 80,
      timeout: 10000,
    }),
    '== dumpsys input_method ==',
    diagAdb(['dumpsys', 'input_method'], {
      filtro: /mInputShown|mCurMethodId|mServedView/,
      maximo: 80,
      timeout: 10000,
    }),
  ].join('\n');
  guardarArchivo('android-e2e-dispositivo.txt', `${dispositivo}\n`);
  const paquete = diagAdb(['dumpsys', 'package', PAQUETE], {
    filtro: /versionName|versionCode|enabled=|codePath=|userId=|pkg=|firstInstallTime|lastUpdateTime/,
    maximo: 80,
  });
  guardarArchivo('android-e2e-paquete.txt', `${paquete}\n`);
  try {
    const logcat = adbConTimeout(20000, 'logcat', '-d', '-v', 'threadtime');
    guardarArchivo('android-e2e-logcat.txt', recortarLogcat(logcat));
  } catch (error) {
    guardarArchivo('android-e2e-logcat.txt', `No se pudo leer logcat: ${error.message}\n`);
  }
}

async function main() {
  prepararEntorno();
  lanzarApp();

  // 1. Humo sin sesión.
  await esperarTexto('Inicia sesión para ver tu colección.');
  check(Boolean(nodoConTexto(volcar(), 'Iniciar sesión')), 'sin sesión la app ofrece Iniciar sesión');
  check(!nodoConTexto(volcar(), 'Sin conexión con la API.', false),
    'sin sesión la app no muestra el aviso de conexión con la API');
  check(!nodoConTexto(volcar(), 'No se pudo iniciar sesión', false),
    'sin sesión no hay error de inicio de sesión');

  // 2. Inicio de sesión con la clave local de prueba.
  await iniciarSesion();
  await esperarCuentaEnCabecera(30000);
  check(Boolean(nodoDeCuenta(volcar())), 'la cabecera muestra la cuenta propietario');
  abrirMenuCuenta();
  const nodosMenu = volcar();
  check(Boolean(nodoConTexto(nodosMenu, 'Cerrar sesión')),
    'el menú de la cuenta ofrece cerrar sesión');
  check(Boolean(nodoConTexto(nodosMenu, 'Catálogo'))
    && Boolean(nodoConTexto(nodosMenu, 'Cuarentena'))
    && Boolean(nodoConTexto(nodosMenu, 'Diagnóstico'))
    && Boolean(nodoConTexto(nodosMenu, 'Privacidad')),
  'el menú de la cuenta reúne Catálogo, Cuarentena, Diagnóstico y Privacidad');
  cerrarMenuCuenta();
  await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Tengo: 30 · Leído: 0'),
    'el resumen de los estados de la cuenta',
    14,
  );
  check(Boolean(nodoConTexto(volcar(), 'Tengo: 30 · Leído: 0')),
    'el resumen muestra los estados Tengo y Leído de la cuenta');
  subirAlPrincipio();
  const nodosInicio = volcar();
  check(nodoConTexto(nodosInicio, 'Mi colección'), 'la portada se titula Mi colección');
  check(nodoConTexto(nodosInicio, 'Buscar por EAN/ISBN'),
    'la búsqueda por EAN/ISBN está visible de entrada');
  check(Boolean(nodoConDesc(nodosInicio, 'Código EAN o ISBN')),
    'el campo de código está disponible de entrada');
  check(!nodoConTexto(volcar(), 'Nueva serie', false),
    'la portada no ofrece alta libre de series');
  const nodosConEscaner = await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Escanear código'),
    'el botón Escanear código',
    5,
  );
  check(nodosConEscaner?.enabled === true,
    'el botón Escanear código está visible y habilitado');
  subirAlPrincipio();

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
  const primeraPaginaDos = await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Zeta E2E 25'),
    'la primera obra de la página 2',
    10,
  );
  check(Boolean(primeraPaginaDos), 'la página 2 muestra las obras restantes');
  check(!nodoConTexto(volcar(), 'Zeta E2E 01'), 'la página 2 ya no muestra la primera obra');
  pulsar(await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Anterior'), 'Anterior en la página 2'));
  await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Página 1 de 2', false), 'el pie de la página 1');
  anterior = await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Anterior'), 'Anterior en la página 1');
  siguiente = await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Siguiente'), 'Siguiente en la página 1');
  check(!anterior.enabled, 'al volver a la página 1 Anterior se deshabilita');
  check(siguiente.enabled, 'al volver a la página 1 Siguiente se habilita');
  subirAlPrincipio();

  // 4. Búsqueda y filtro por editorial.
  asegurarCampoFiltro();
  await escribirEn('Buscar por título o editorial', 'Zeta E2E 01');
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–1 de 1', false),
    'el pie con un solo resultado', 8);
  subirAlPrincipio();
  await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Zeta E2E 01'),
    'la obra buscada por título', 10);
  check(Boolean(nodoConTexto(volcar(), 'Zeta E2E 01')), 'la búsqueda deja la obra buscada');
  check(!nodoConTexto(volcar(), 'Zeta E2E 02'), 'la búsqueda retira las demás obras');
  subirAlPrincipio();
  limpiarCampo('Buscar por título o editorial', 'Zeta E2E 01'.length);
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–24 de 30', false),
    'el pie de la colección completa', 10);

  subirAlPrincipio();
  const selector = await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Todas las editoriales'),
    'el selector de editorial',
    8,
  );
  pulsar(selector);
  await esperarTexto('Editorial E2E Beta', 15000);
  pulsarTexto('Editorial E2E Beta');
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–10 de 10', false),
    'el pie filtrado por editorial', 10);
  subirAlPrincipio();
  await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Zeta E2E 11'),
    'la primera obra de la editorial filtrada', 10);
  check(Boolean(nodoConTexto(volcar(), 'Zeta E2E 11')),
    'el filtro por editorial muestra las obras de esa editorial');
  check(!nodoConTexto(volcar(), 'Zeta E2E 01'),
    'el filtro por editorial retira las de otras editoriales');
  subirAlPrincipio();
  const selectorFiltrado = await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Editorial E2E Beta'),
    'el selector con la editorial filtrada',
    8,
  );
  pulsar(selectorFiltrado);
  await esperarTexto('Todas las editoriales', 15000);
  pulsarTexto('Todas las editoriales');
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–24 de 30', false),
    'el pie de la colección completa tras quitar el filtro', 10);

  // 5. Búsqueda por código y estados Tengo/Leído independientes.
  const token = CLAVE;
  let selloCodigo = Date.now() % 1e9;
  let codigoFicha = calcularEan13(`977${String(selloCodigo).padStart(9, '0')}`);
  if (codigoFicha === '9780306406157') {
    selloCodigo = (selloCodigo + 1) % 1e9;
    codigoFicha = calcularEan13(`977${String(selloCodigo).padStart(9, '0')}`);
  }
  const tituloCodigo = `Ficha Código Android ${Date.now()}`;
  const coleccionCodigo = 'Colección Código Android';
  const editorialCodigo = 'Editorial Código Android';
  const fichaCodigo = await api(token, 'POST', '/api/biblioteca/fichas', {
    coleccion: coleccionCodigo,
    titulo: tituloCodigo,
    editorial: editorialCodigo,
    numero: 1,
    edicion: 'Rústica',
    codigoEan: codigoFicha,
  });
  check(Boolean(fichaCodigo.id), 'la API crea una ficha de catálogo con su código EAN');

  const esperarEstadoFicha = (esperado, descripcion) => esperarApi(descripcion, async () => {
    const pagina = await api(token, 'GET', `/api/mi-coleccion?texto=${encodeURIComponent(tituloCodigo)}`);
    const grupo = pagina.grupos.find((elemento) => elemento.titulo === tituloCodigo);
    if (esperado.total === 0) {
      return pagina.total === 0 ? { total: 0 } : null;
    }
    return grupo && grupo.tengo === esperado.tengo && grupo.leido === esperado.leido ? grupo : null;
  });

  subirAlPrincipio();
  await escribirEn('Código EAN o ISBN', codigoFicha);
  pulsarTexto('Buscar');
  await esperarTexto(tituloCodigo, 30000);
  const nodosFicha = volcar();
  check(nodoConTexto(nodosFicha, `EAN/ISBN: ${codigoFicha}`),
    'la búsqueda por código muestra la ficha encontrada con su código');
  check(nodosFicha.some((nodo) => nodo.text.includes(editorialCodigo)
    && nodo.text.includes('Tomo 1 · Rústica')),
  'la ficha encontrada muestra su editorial, número y edición');
  check(nodoConTexto(nodosFicha, 'Abrir obra') !== undefined,
    'la ficha encontrada se puede abrir en el detalle de la obra');

  pulsar(esperarBotonHabilitado('Tengo'));
  await esperarTexto('Estados guardados.', 30000);
  const trasTengo = await esperarEstadoFicha({ tengo: 1, leido: 0 }, 'Tengo marcado sin Leído');
  check(trasTengo.tengo === 1 && trasTengo.leido === 0,
    'marcar Tengo guarda el estado sin marcar Leído');

  pulsar(esperarBotonHabilitado('Leído'));
  const trasLeido = await esperarEstadoFicha({ tengo: 1, leido: 1 }, 'Leído sobre la misma ficha');
  check(trasLeido.tengo === 1 && trasLeido.leido === 1,
    'marcar Leído conserva Tengo en la misma ficha');

  pulsar(esperarBotonHabilitado('Tengo'));
  const soloLeido = await esperarEstadoFicha({ tengo: 0, leido: 1 }, 'Leído sin Tengo');
  check(soloLeido.tengo === 0 && soloLeido.leido === 1,
    'quitar Tengo conserva Leído');

  pulsar(esperarBotonHabilitado('Leído'));
  await esperarEstadoFicha({ total: 0 }, 'quitar la asociación al vaciar los dos estados');
  check(true, 'dejar Tengo y Leído vacíos retira la ficha de Mi colección');

  await api(token, 'DELETE', `/api/biblioteca/fichas/${fichaCodigo.id}`);
  check(true, 'la ficha de prueba se borra del catálogo sin quedar asociada');

  // 6. Detalle de obra y estados desde la ficha del catálogo.
  const coleccionDemo = await api(token, 'GET',
    `/api/mi-coleccion?texto=${encodeURIComponent('Zeta E2E 01')}`);
  const obraDemo = coleccionDemo.grupos.find((elemento) => elemento.titulo === 'Zeta E2E 01');
  check(Boolean(obraDemo && obraDemo.editorial === 'Editorial E2E Alfa'),
    'la API devuelve la obra de demostración con su editorial');

  subirAlPrincipio();
  asegurarCampoFiltro();
  await escribirEn('Buscar por título o editorial', 'Zeta E2E 01');
  await buscarDesplazando((nodos) => nodoConTexto(nodos, '1–1 de 1', false),
    'el pie con una sola obra', 14);
  subirAlPrincipio();
  const nodoObra = await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Editorial E2E Alfa'),
    'la obra Zeta E2E 01 en el listado', 12);
  pulsar(nodoObra);
  await esperarTexto('← Mi colección', 30000);
  await esperarTexto('Zeta E2E 01', 30000);
  const nodosObra = volcar();
  check(nodoConTexto(nodosObra, 'Zeta E2E 01'), 'el detalle muestra el título de la obra');
  check(Boolean(nodoConTexto(nodosObra, 'Editorial E2E Alfa', false)),
    'el detalle muestra la editorial de la obra');
  check(nodoConTexto(nodosObra, 'Tomo 1 · Rústica'),
    'el detalle etiqueta la ficha con su número y edición');
  check(!nodoConTexto(volcar(), 'Nueva serie', false),
    'el detalle no ofrece alta libre de series');
  check(!nodoConTexto(volcar(), 'Añadir tomo', false),
    'el detalle no ofrece alta libre de tomos');

  const detalleEstado = async (esperaLeido) => esperarApi(
    esperaLeido ? 'Leído guardado en el detalle de obra' : 'Leído retirado en el detalle de obra',
    async () => {
      const detalle = await api(token, 'GET',
        `/api/mi-coleccion/${obraDemo.obraId}?editorial=${encodeURIComponent(obraDemo.editorial)}`);
      const ficha = detalle.fichas.find((elemento) => elemento.numero === 1
        && elemento.edicion === 'Rústica');
      return ficha && ficha.tengo === true && ficha.leido === esperaLeido ? ficha : null;
    },
  );

  pulsar(esperarBotonHabilitado('Leído'));
  const fichaLeida = await detalleEstado(true);
  check(fichaLeida.tengo === true && fichaLeida.leido === true,
    'marcar Leído desde la obra conserva Tengo');

  pulsar(esperarBotonHabilitado('Leído'));
  const fichaRestaurada = await detalleEstado(false);
  check(fichaRestaurada.tengo === true && fichaRestaurada.leido === false,
    'quitar Leído desde la obra conserva Tengo');

  pulsarTexto('← Mi colección');
  await esperarSinTexto('← Mi colección', 30000);
  await esperarCuentaEnCabecera(30000);
  subirAlPrincipio();
  await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Tengo: 30 · Leído: 0'),
    'el resumen de Mi colección restaurado',
    14,
  );
  check(true, 'el detalle de obra deja los estados de la cuenta como estaban');

  // 7. Catálogo separado de los estados de cuenta.
  subirAlPrincipio();
  abrirMenuCuenta();
  pulsarTexto('Catálogo');
  await esperarTextoQueContenga('separado de los estados de cada cuenta', 30000);
  const nodosCatalogo = volcar();
  check(nodoConTexto(nodosCatalogo, 'Catálogo'), 'el Catálogo se abre desde Mi colección');
  await buscarDesplazando((nodos) => nodoConTexto(nodos, 'Nueva ficha'),
    'el botón Nueva ficha del Catálogo', 6);
  const nodosCatalogoAcciones = volcar();
  check(nodoConTexto(nodosCatalogoAcciones, 'Nueva ficha') !== undefined
    && nodoConTexto(nodosCatalogoAcciones, 'Importar CSV') !== undefined,
  'el Catálogo mantiene el alta y la importación desde administración');
  check(!nodoConTexto(nodosCatalogoAcciones, 'Lo tengo', false),
    'el Catálogo no ofrece asociar fichas desde administración');
  pulsarTexto('← Mi colección');
  await esperarSinTexto('← Mi colección', 30000);
  await esperarCuentaEnCabecera(30000);

  // 8. Diagnóstico local.
  subirAlPrincipio();
  abrirMenuCuenta();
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
  check(nodoConTexto(nodosDiagnostico, 'Sesión'),
    'el diagnóstico muestra el estado de la sesión');
  check(nodoConTexto(nodosDiagnostico, 'Clave local guardada'),
    'el diagnóstico declara la clave local guardada');
  check(!nodoConTexto(nodosDiagnostico, 'Token', false),
    'el diagnóstico no muestra caducidad de token');
  check(!nodosDiagnostico.some((nodo) => /^\d{4}-\d{2}-\d{2} \d{2}:\d{2} UTC$/.test(nodo.text)),
    'el diagnóstico no muestra fechas UTC de caducidad');
  check(!nodosDiagnostico.some((nodo) => nodo.text.includes(CLAVE)),
    'el diagnóstico no muestra la clave local');
  pulsarTexto('Comprobar ahora');
  await esperarTexto('La API responde', 30000);
  check(nodoConTexto(volcar(), 'Sana'), 'Comprobar ahora mantiene la API sana');
  pulsarTexto('← Volver');
  await esperarSinTexto('← Volver', 30000);
  await esperarCuentaEnCabecera(30000);
  subirAlPrincipio();
  await esperarTexto('Buscar por EAN/ISBN', 30000);
  check(true, 'el diagnóstico vuelve a Mi colección con la sesión abierta');

  // 8 bis. Privacidad desde el menú, con la misma sesión.
  subirAlPrincipio();
  abrirMenuCuenta();
  pulsarTexto('Privacidad');
  await esperarTextoQueContenga('Qué datos guarda esta aplicación', 30000);
  const nodosPrivacidad = volcar();
  check(nodoConTexto(nodosPrivacidad, 'Privacidad'),
    'la privacidad se abre desde el menú de la cuenta');
  check(nodoConTexto(nodosPrivacidad, 'Qué se guarda'),
    'la privacidad explica qué datos se guardan');
  check(nodoConTexto(nodosPrivacidad, 'Terceros y seguimiento'),
    'la privacidad declara terceros y seguimiento');
  check(!nodoConTexto(nodosPrivacidad, 'Cerrar sesión'),
    'el menú de la cuenta queda cerrado al abrir la privacidad');
  const nodoAviso = buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Abrir aviso privado de vulnerabilidades'),
    'el botón del aviso privado de vulnerabilidades',
    6,
  );
  check(Boolean(nodoAviso), 'la privacidad ofrece el aviso privado de vulnerabilidades');
  subirAlPrincipio();
  pulsarTexto('← Volver');
  await esperarSinTexto('← Volver', 30000);
  await esperarCuentaEnCabecera(30000);
  subirAlPrincipio();
  await esperarTexto('Buscar por EAN/ISBN', 30000);
  check(true, 'la privacidad vuelve a Mi colección con la sesión abierta');

  // 9. Cuarentena: se siembra una fila sin conciliar por la API.
  const rutaRetirada = await peticionHttp({
    url: `${API}/api/series`,
    cabeceras: { authorization: `Bearer ${token}` },
  });
  check(rutaRetirada.estado === 404, 'la API retiró la lectura antigua de series');
  const coleccionAntes = await api(token, 'GET', '/api/mi-coleccion');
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
  const coleccionDespues = await api(token, 'GET', '/api/mi-coleccion');
  const bibliotecaDespues = await api(token, 'GET', '/api/biblioteca/fichas');
  check(coleccionDespues.total === coleccionAntes.total
    && coleccionDespues.totalTengo === coleccionAntes.totalTengo
    && coleccionDespues.totalLeido === coleccionAntes.totalLeido,
  'la cuarentena no altera el recuento de Mi colección');
  check(bibliotecaDespues.total === bibliotecaAntes.total,
    'la cuarentena no altera el recuento del Catálogo');

  const resumenCuarentena = filasApi.length === 1
    ? '1 fila sin conciliar'
    : `${filasApi.length} filas sin conciliar`;

  subirAlPrincipio();
  abrirMenuCuenta();
  pulsarTexto('Cuarentena');
  await esperarTexto(resumenCuarentena, 30000);
  const nodosCuarentena = volcar();
  check(nodoConTexto(nodosCuarentena, 'Cuarentena'), 'la cuarentena se abre desde Mi colección');
  check(nodoConTexto(nodosCuarentena, 'Filas sin conciliar, en solo lectura.'),
    'la cuarentena declara la solo lectura');
  check(nodoConTexto(nodosCuarentena, 'separadas de la colección y del Catálogo', false),
    'la cuarentena declara su separación de Mi colección y del Catálogo');
  check(nodoConTexto(nodosCuarentena, 'sin conciliar'), 'la fila se marca como sin conciliar');
  check(nodoConTexto(nodosCuarentena, tituloCuarentena), 'la fila de cuarentena muestra su serie');
  check(nodoConTexto(nodosCuarentena, `${editorialCuarentena} · N.º 7 · Integral`),
    'la fila de cuarentena muestra editorial, número y edición');
  check(nodoConTexto(nodosCuarentena, `Código: ${codigoCuarentena}`),
    'la fila de cuarentena muestra su código EAN/ISBN');
  check(!nodosCuarentena.some((nodo) => ['Borrar', 'Nueva ficha', 'Editar', 'Enlazar',
    'Lo tengo', 'Nueva serie', 'Añadir serie'].includes(nodo.text)),
  'la cuarentena no ofrece acciones de escritura');
  pulsarTexto('← Colección');
  await esperarSinTexto('← Colección', 30000);
  await esperarCuentaEnCabecera(30000);
  subirAlPrincipio();
  await buscarDesplazando(
    (nodos) => nodoConTexto(nodos, 'Tengo: 30 · Leído: 0'),
    'el resumen de Mi colección tras visitar la cuarentena',
    14,
  );
  check(true, 'la cuarentena deja Mi colección como estaba');

  // 10. Cierre de sesión.
  subirAlPrincipio();
  abrirMenuCuenta();
  pulsarTexto('Cerrar sesión');
  await esperarTexto('Inicia sesión para ver tu colección.', 30000);
  const nodosFinal = volcar();
  check(nodoConTexto(nodosFinal, 'Iniciar sesión'), 'el cierre de sesión vuelve al estado sin sesión');
  check(!nodoConTexto(nodosFinal, 'Cerrar sesión'), 'el cierre de sesión retira la cabecera con sesión');
  check(!nodoConTexto(nodosFinal, 'Tengo: 30 · Leído: 0', false),
    'el cierre de sesión deja de mostrar la colección');
  const actividad = adb('shell', 'dumpsys', 'activity', 'activities');
  check(/topResumedActivity=.*com\.lanuzalorenzo\.comicteca/.test(actividad),
    'el cierre de sesión no rebota al navegador');

  console.log(`E2E Android completada: ${comprobaciones} comprobaciones.`);
}

main().catch((error) => {
  try {
    const nodos = volcar();
    console.error(`Pantalla en el fallo: ${redactar(resumen(nodos))}`);
    guardarArchivo('android-e2e-fallo.xml',
      `<?xml version="1.0"?>\n<textos>${escaparXml(resumen(nodos))}</textos>\n`);
  } catch {
    // Si ni siquiera se puede volcar, se conserva el error original.
  }
  recopilarDiagnostico();
  console.error(redactar(error.stack || String(error)));
  process.exit(1);
});
