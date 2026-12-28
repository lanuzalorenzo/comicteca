#!/usr/bin/env bash
# Humo posterior al despliegue de la API publicada: comprueba que /health
# responde sano tras calentar y que la mediana en caliente no supera el umbral.
# Opcionalmente exige que la ruta protegida responda 401 sin token.
#
# La telemetría inmediata es el resumen del run ($GITHUB_STEP_SUMMARY):
# Application Insights está preparado en la plantilla, no desplegado (docs/costes-observabilidad.md).
#
# Uso: scripts/humo-api-publicada.sh <url-base> [opciones]
#   --umbral-ms N           umbral de la mediana de /health (por defecto 3000)
#   --peticiones N          muestras medidas (por defecto 5)
#   --calentamiento N       peticiones previas que no cuentan (por defecto 1)
#   --timeout N             tiempo máximo por petición en segundos (por defecto 90)
#   --exigir-protegida      exige 401 en /api/mi-coleccion sin token
#   --autoprueba            ejecuta la autoprueba local
set -euo pipefail

script="$(cd "$(dirname "$0")" && pwd)/$(basename "$0")"

autoprueba_temporal=""
autoprueba_pid=""

autoprueba() {
    local temporal servidor puerto codigo
    temporal="$(mktemp -d)"
    autoprueba_temporal="$temporal"
    servidor="$temporal/servidor.py"
    puerto="$temporal/puerto"

    cat > "$servidor" <<'PY'
import sys
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlsplit


class Manejador(BaseHTTPRequestHandler):
    def log_message(self, formato, *argumentos):
        return

    def responder(self, estado, cuerpo, tipo="text/plain"):
        datos = cuerpo.encode("utf-8")
        self.send_response(estado)
        self.send_header("Content-Type", tipo)
        self.send_header("Content-Length", str(len(datos)))
        self.end_headers()
        self.wfile.write(datos)

    def do_GET(self):
        ruta = urlsplit(self.path).path
        if ruta == "/sano/health":
            self.responder(200, "Healthy")
        elif ruta == "/malo/health":
            self.responder(200, "Unhealthy")
        elif ruta == "/protegida-mala/health":
            self.responder(200, "Healthy")
        elif ruta == "/lento/health":
            time.sleep(0.2)
            self.responder(200, "Healthy")
        elif ruta == "/sano/api/mi-coleccion":
            self.responder(401, "")
        elif ruta == "/protegida-mala/api/mi-coleccion":
            self.responder(200, "{}", "application/json")
        else:
            self.responder(404, "")


servidor = ThreadingHTTPServer(("127.0.0.1", 0), Manejador)
with open(sys.argv[1], "w", encoding="utf-8") as archivo:
    archivo.write(str(servidor.server_port))
servidor.serve_forever()
PY

    python3 "$servidor" "$puerto" &
    autoprueba_pid=$!
    trap 'if [ -n "${autoprueba_pid:-}" ]; then kill "$autoprueba_pid" 2>/dev/null || true; fi; rm -rf "${autoprueba_temporal:-}"' EXIT

    for _ in $(seq 1 50); do
        [ -s "$puerto" ] && break
        sleep 0.1
    done
    if [ ! -s "$puerto" ]; then
        echo "FALLO autoprueba: el servidor local no arrancó" >&2
        exit 1
    fi
    local base="http://127.0.0.1:$(cat "$puerto")"

    comprobar() { # comprobar <ok|fallo> <nombre> <args...>
        local esperado="$1" nombre="$2"
        shift 2
        local resultado=0
        GITHUB_STEP_SUMMARY="$temporal/resumen" bash "$script" "$@" >"$temporal/salida" 2>&1 || resultado=$?
        if [ "$esperado" = "ok" ] && [ "$resultado" -ne 0 ]; then
            echo "FALLO autoprueba: $nombre debía pasar" >&2
            cat "$temporal/salida" >&2
            exit 1
        fi
        if [ "$esperado" = "fallo" ] && [ "$resultado" -eq 0 ]; then
            echo "FALLO autoprueba: $nombre debía fallar" >&2
            cat "$temporal/salida" >&2
            exit 1
        fi
        if [ "$nombre" = "protegida no da 401" ] && ! grep -q "la ruta protegida sin token respondió 200" "$temporal/salida"; then
            echo "FALLO autoprueba: el caso de ruta protegida no llegó a comprobar el 401" >&2
            cat "$temporal/salida" >&2
            exit 1
        fi
    }

    comprobar ok "sano con protegida" "$base/sano" \
        --umbral-ms 5000 --peticiones 2 --calentamiento 1 --timeout 10 --exigir-protegida
    comprobar fallo "cuerpo no sano" "$base/malo" \
        --umbral-ms 5000 --peticiones 2 --calentamiento 1 --timeout 10
    comprobar fallo "umbral superado" "$base/lento" \
        --umbral-ms 50 --peticiones 2 --calentamiento 1 --timeout 10
    comprobar fallo "protegida no da 401" "$base/protegida-mala" \
        --umbral-ms 5000 --peticiones 1 --calentamiento 0 --timeout 10 --exigir-protegida

    kill "$autoprueba_pid" 2>/dev/null || true
    wait "$autoprueba_pid" 2>/dev/null || true
    autoprueba_pid=""
    rm -rf "$autoprueba_temporal"
    autoprueba_temporal=""
    trap - EXIT
    echo "autoprueba correcta"
}

if [ "${1:-}" = "--autoprueba" ]; then
    autoprueba
    exit 0
fi

uso() {
    echo "Uso: $0 <url-base> [--umbral-ms N] [--peticiones N] [--calentamiento N] [--timeout N] [--exigir-protegida]" >&2
}

base="${1:-}"
[ -n "$base" ] || { uso; exit 2; }
shift

umbral_ms=3000
peticiones=5
calentamiento=1
timeout_s=90
exigir_protegida=no

while [ "$#" -gt 0 ]; do
    case "$1" in
        --umbral-ms)
            [ "$#" -ge 2 ] || { uso; exit 2; }
            umbral_ms="$2"
            shift 2
            ;;
        --peticiones)
            [ "$#" -ge 2 ] || { uso; exit 2; }
            peticiones="$2"
            shift 2
            ;;
        --calentamiento)
            [ "$#" -ge 2 ] || { uso; exit 2; }
            calentamiento="$2"
            shift 2
            ;;
        --timeout)
            [ "$#" -ge 2 ] || { uso; exit 2; }
            timeout_s="$2"
            shift 2
            ;;
        --exigir-protegida)
            exigir_protegida=si
            shift
            ;;
        *)
            echo "Opción desconocida: $1" >&2
            uso
            exit 2
            ;;
    esac
done

for numero in "$umbral_ms" "$peticiones" "$calentamiento" "$timeout_s"; do
    [[ "$numero" =~ ^[0-9]+$ ]] || { echo "Valor numérico inválido: $numero" >&2; exit 2; }
done
[ "$peticiones" -ge 1 ] || { echo "--peticiones tiene que ser al menos 1" >&2; exit 2; }
[ "$timeout_s" -ge 1 ] || { echo "--timeout tiene que ser al menos 1" >&2; exit 2; }

base="${base%/}"
case "$base" in
    http://*|https://*) ;;
    *) echo "FALLO: la URL base tiene que ser http:// o https://" >&2; exit 2 ;;
esac
case "$base" in
    *" "*|*$'\t'*|*$'\n'*) echo "FALLO: la URL base lleva espacios" >&2; exit 2 ;;
esac

temporal="$(mktemp -d)"
trap 'rm -rf "$temporal"' EXIT
cuerpo="$temporal/cuerpo"
resumen=""

anotar() { resumen="${resumen}$1"$'\n'; }
publicar_resumen() {
    if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
        {
            echo "### Humo de la API publicada"
            printf '%s' "$resumen"
            echo "Telemetría inmediata: resumen del run; Application Insights sigue sin desplegar."
        } >> "$GITHUB_STEP_SUMMARY"
    fi
}
terminar() {
    publicar_resumen
    exit "$1"
}
fallo() {
    echo "FALLO: $1" >&2
}

medir() { # medir <url> -> estado, tiempo_ms
    local salida
    if ! salida="$(curl -sS --max-time "$timeout_s" -o "$cuerpo" -w '%{http_code} %{time_total}' "$1" 2>"$temporal/curl.err")"; then
        return 1
    fi
    estado="${salida%% *}"
    local tiempo_s="${salida##* }"
    tiempo_ms="$(awk -v segundos="$tiempo_s" 'BEGIN { printf "%.0f", segundos * 1000 }')"
    return 0
}

exigir_sano() { # exigir_sano <contexto>
    if [ "$estado" != "200" ]; then
        fallo "$1: $base/health respondió $estado"
        anotar "Estado: fallo ($1: estado $estado)"
        terminar 1
    fi
    local texto
    texto="$(tr -d '\r\n' < "$cuerpo")"
    if [ "$texto" != "Healthy" ]; then
        fallo "$1: /health no respondió Healthy"
        anotar "Estado: fallo ($1: cuerpo no sano)"
        terminar 1
    fi
}

anotar "URL: $base/health"
anotar "Umbral: $umbral_ms ms; muestras: $peticiones; calentamiento: $calentamiento"

for intento in $(seq 1 "$calentamiento"); do
    if ! medir "$base/health"; then
        fallo "calentamiento $intento: no responde $base/health"
        anotar "Estado: fallo (calentamiento sin respuesta)"
        terminar 1
    fi
    exigir_sano "calentamiento $intento"
done

muestras=""
for intento in $(seq 1 "$peticiones"); do
    if ! medir "$base/health"; then
        fallo "medición $intento: no responde $base/health"
        anotar "Estado: fallo (medición sin respuesta)"
        terminar 1
    fi
    exigir_sano "medición $intento"
    muestras="$muestras $tiempo_ms"
done

estadisticas="$(printf '%s\n' $muestras | sort -n | awk '
    { valores[NR] = $1 }
    END {
        if (NR % 2 == 1) {
            mediana = valores[(NR + 1) / 2]
        } else {
            mediana = (valores[NR / 2] + valores[NR / 2 + 1]) / 2
        }
        printf "%.0f %.0f %.0f", valores[1], mediana, valores[NR]
    }
')"
read -r minimo mediana maximo <<<"$estadisticas"

anotar "Muestras /health: $peticiones; mediana: $mediana ms; rango: $minimo–$maximo ms; umbral: $umbral_ms ms"
if [ "$mediana" -gt "$umbral_ms" ]; then
    fallo "/health en caliente: mediana $mediana ms supera el umbral de $umbral_ms ms"
    anotar "Estado: fallo (mediana supera el umbral)"
    terminar 1
fi
echo "ok - /health en caliente: $minimo–$maximo ms, mediana $mediana ms (umbral $umbral_ms ms)"

if [ "$exigir_protegida" = "si" ]; then
    codigo="$(curl -sS --max-time "$timeout_s" -o /dev/null -w '%{http_code}' \
        "$base/api/mi-coleccion?pagina=1&porPagina=24" 2>/dev/null || true)"
    if [ "$codigo" != "401" ]; then
        fallo "la ruta protegida sin token respondió ${codigo:-sin respuesta} y se esperaba 401"
        anotar "Ruta protegida sin token: ${codigo:-sin respuesta} (se esperaba 401)"
        anotar "Estado: fallo (ruta protegida)"
        terminar 1
    fi
    echo "ok - /api/mi-coleccion sin token responde 401"
    anotar "Ruta protegida sin token: 401"
fi

anotar "Estado: sano"
echo "ok - humo correcto"
terminar 0
