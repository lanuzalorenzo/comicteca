// Lector de códigos EAN-13 para la web.
//
// Abre una vista modal con vídeo de la cámara trasera (solo en contexto
// seguro), usa BarcodeDetector cuando el navegador lo ofrece con EAN-13 y, si
// no, un respaldo empaquetado en el propio origen: @zxing/library 0.21.3
// (umd/index.min.js, Apache-2.0; licencia en js/zxing.LICENSE.txt). No usa CDN
// ni eval/worker/blob, así que la CSP de la web (script-src 'self') ya lo
// admite. Detiene la cámara y libera los recursos al leer o al cancelar.

const ERROR_PERMISO =
    'No se ha dado permiso para usar la cámara. Actívalo en el navegador e inténtalo de nuevo.';
const ERROR_SIN_CAMARA = 'No se encontró ninguna cámara en este dispositivo.';
const ERROR_CAMARA_OCUPADA = 'La cámara está ocupada por otra aplicación.';
const ERROR_CAMARA = 'No se pudo iniciar la cámara. Puedes escribir el código a mano.';
const ERROR_INSEGURO =
    'La cámara solo está disponible en una conexión segura (HTTPS). Puedes escribir el código a mano.';
const ERROR_SIN_API =
    'Este navegador no permite usar la cámara. Puedes escribir el código a mano.';
const ERROR_SIN_LECTOR =
    'No hay lector de códigos disponible en este navegador. Puedes escribir el código a mano.';

function esEan13Valido(valor) {
    if (typeof valor !== 'string' || !/^\d{13}$/.test(valor)) {
        return false;
    }

    let suma = 0;
    for (let posicion = 0; posicion < 12; posicion++) {
        const digito = valor.charCodeAt(posicion) - 48;
        suma += posicion % 2 === 0 ? digito : digito * 3;
    }

    return (10 - (suma % 10)) % 10 === valor.charCodeAt(12) - 48;
}

function resultado(codigo, error, cancelado = false) {
    return { ok: codigo !== null, codigo, error, cancelado };
}

function mensajeDeCamara(error) {
    const nombre = error && error.name ? error.name : '';
    if (nombre === 'NotAllowedError' || nombre === 'PermissionDeniedError' || nombre === 'SecurityError') {
        return ERROR_PERMISO;
    }

    if (nombre === 'NotFoundError' || nombre === 'DevicesNotFoundError' || nombre === 'OverconstrainedError') {
        return ERROR_SIN_CAMARA;
    }

    if (nombre === 'NotReadableError' || nombre === 'TrackStartError') {
        return ERROR_CAMARA_OCUPADA;
    }

    return ERROR_CAMARA;
}

async function crearDetectorNativo() {
    if (typeof window.BarcodeDetector !== 'function') {
        return null;
    }

    try {
        if (typeof window.BarcodeDetector.getSupportedFormats === 'function') {
            const formatos = await window.BarcodeDetector.getSupportedFormats();
            if (!Array.isArray(formatos) || !formatos.includes('ean_13')) {
                return null;
            }
        }

        return new window.BarcodeDetector({ formats: ['ean_13'] });
    } catch {
        return null;
    }
}

function cargarZxing() {
    if (window.ZXing) {
        return Promise.resolve(window.ZXing);
    }

    if (!window.__comictecaZxingPromesa) {
        window.__comictecaZxingPromesa = new Promise((resolve, reject) => {
            const script = document.createElement('script');
            script.src = new URL('js/zxing.min.js', document.baseURI).href;
            script.async = true;
            script.onload = () => {
                if (window.ZXing) {
                    resolve(window.ZXing);
                } else {
                    window.__comictecaZxingPromesa = null;
                    reject(new Error('sin-lector'));
                }
            };
            script.onerror = () => {
                window.__comictecaZxingPromesa = null;
                reject(new Error('sin-lector'));
            };
            document.head.appendChild(script);
        });
    }

    return window.__comictecaZxingPromesa;
}

async function crearLectorZxing() {
    const ZXing = await cargarZxing();
    const hints = new Map();
    hints.set(ZXing.DecodeHintType.POSSIBLE_FORMATS, [ZXing.BarcodeFormat.EAN_13]);
    hints.set(ZXing.DecodeHintType.TRY_HARDER, true);
    return new ZXing.BrowserMultiFormatReader(hints, 200);
}

function construirVista() {
    const fondo = document.createElement('div');
    fondo.className = 'escaner-fondo';
    fondo.setAttribute('role', 'dialog');
    fondo.setAttribute('aria-modal', 'true');
    fondo.setAttribute('aria-labelledby', 'escaner-titulo');

    const caja = document.createElement('div');
    caja.className = 'escaner-caja';

    const titulo = document.createElement('h2');
    titulo.id = 'escaner-titulo';
    titulo.textContent = 'Escanear código';

    const video = document.createElement('video');
    video.className = 'escaner-video';
    video.setAttribute('playsinline', '');
    video.setAttribute('muted', '');
    video.muted = true;
    video.autoplay = true;

    const estado = document.createElement('p');
    estado.className = 'escaner-estado';
    estado.setAttribute('role', 'status');
    estado.setAttribute('aria-live', 'polite');
    estado.textContent = 'Preparando la cámara…';

    const acciones = document.createElement('div');
    acciones.className = 'escaner-acciones';
    const cancelar = document.createElement('button');
    cancelar.type = 'button';
    cancelar.className = 'boton boton-secundario';
    cancelar.textContent = 'Cancelar';
    acciones.appendChild(cancelar);

    caja.append(titulo, video, estado, acciones);
    fondo.appendChild(caja);
    document.body.appendChild(fondo);

    return { fondo, video, estado, cancelar };
}

export async function escanearCodigo() {
    if (!window.isSecureContext) {
        return resultado(null, ERROR_INSEGURO);
    }

    if (!navigator.mediaDevices || typeof navigator.mediaDevices.getUserMedia !== 'function') {
        return resultado(null, ERROR_SIN_API);
    }

    return new Promise((resolve) => {
        const { fondo, video, estado, cancelar } = construirVista();
        let terminado = false;
        let stream = null;
        let temporizador = null;
        let nativo = null;
        let lectorZxing = null;

        const limpiarTemporizador = () => {
            if (temporizador !== null) {
                window.clearTimeout(temporizador);
                temporizador = null;
            }
        };

        const terminar = (desenlace) => {
            if (terminado) {
                return;
            }

            terminado = true;
            limpiarTemporizador();
            document.removeEventListener('keydown', alPulsarTecla, true);
            if (stream) {
                for (const pista of stream.getTracks()) {
                    pista.stop();
                }
                stream = null;
            }

            video.pause();
            video.srcObject = null;
            if (fondo.parentNode) {
                fondo.parentNode.removeChild(fondo);
            }

            resolve(desenlace);
        };

        const cancelarEscaneo = () => terminar(resultado(null, null, true));

        function alPulsarTecla(evento) {
            if (evento.key === 'Escape') {
                evento.preventDefault();
                cancelarEscaneo();
            }
        }

        cancelar.addEventListener('click', cancelarEscaneo);
        document.addEventListener('keydown', alPulsarTecla, true);

        const emitir = (valor) => {
            const codigo = typeof valor === 'string' ? valor.trim() : '';
            if (esEan13Valido(codigo)) {
                terminar(resultado(codigo, null));
                return true;
            }

            return false;
        };

        const bucle = async () => {
            if (terminado) {
                return;
            }

            try {
                if (video.readyState >= 2 && video.videoWidth > 0) {
                    if (nativo) {
                        try {
                            const detecciones = await nativo.detect(video);
                            for (const deteccion of detecciones) {
                                if (emitir(deteccion && deteccion.rawValue)) {
                                    return;
                                }
                            }
                        } catch {
                            // Si la detección nativa falla en marcha, se sigue con ZXing.
                            nativo = null;
                        }
                    }

                    if (!nativo && !terminado) {
                        if (!lectorZxing) {
                            lectorZxing = await crearLectorZxing();
                        }

                        if (terminado) {
                            return;
                        }

                        try {
                            const leido = lectorZxing.decode(video);
                            const texto = leido && (leido.getText ? leido.getText() : leido.text);
                            if (emitir(texto)) {
                                return;
                            }
                        } catch {
                            // NotFoundException es lo normal mientras no hay código en el encuadre.
                        }
                    }
                }
            } catch {
                // Si no se pudo cargar el respaldo, no hay lector: se avisa con claridad.
                terminar(resultado(null, ERROR_SIN_LECTOR));
                return;
            }

            if (!terminado) {
                temporizador = window.setTimeout(bucle, 160);
            }
        };

        (async () => {
            try {
                stream = await navigator.mediaDevices.getUserMedia({
                    audio: false,
                    video: {
                        facingMode: { ideal: 'environment' },
                        width: { ideal: 1280 },
                        height: { ideal: 720 }
                    }
                });
            } catch (error) {
                terminar(resultado(null, mensajeDeCamara(error)));
                return;
            }

            if (terminado) {
                for (const pista of stream.getTracks()) {
                    pista.stop();
                }
                return;
            }

            video.srcObject = stream;
            try {
                await video.play();
            } catch {
                // Algunos navegadores resuelven play() antes de tener el primer fotograma.
            }

            if (terminado) {
                return;
            }

            nativo = await crearDetectorNativo();
            if (terminado) {
                return;
            }

            if (!nativo) {
                try {
                    lectorZxing = await crearLectorZxing();
                } catch {
                    terminar(resultado(null, ERROR_SIN_LECTOR));
                    return;
                }
            }

            if (terminado) {
                return;
            }

            estado.textContent = 'Apunta al código de barras EAN-13…';
            bucle();
        })();
    });
}
