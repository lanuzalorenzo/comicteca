#!/usr/bin/env bash
# Orquesta la prueba e2e de Android en local o en el CI:
#  1. compila la API y arranca la API local sobre HTTP con clave de prueba;
#  2. genera una configuración local de prueba y compila el APK;
#  3. instala el APK en el emulador;
#  4. conecta el puerto con adb reverse y ejecuta la prueba;
#  5. limpia los procesos y restaura la configuración local al terminar.
#
# Requiere un emulador Android 15 (API 35) google_apis ya arrancado y
# AndroidSdkDirectory/JavaSdkDirectory o ANDROID_HOME/JAVA_HOME apuntando al
# SDK y al JDK 21.
set -euo pipefail

dir="$(cd "$(dirname "$0")" && pwd)"
e2e="$(cd "$dir/.." && pwd)"
raiz="$(cd "$e2e/../.." && pwd)"
logs="${RUNNER_TEMP:-/tmp}"
export RUNNER_TEMP="$logs"

api_port="${COMICTECA_ANDROID_API_PORT:-5194}"
clave="${COMICTECA_ANDROID_CLAVE:-clave-android-e2e}"
export COMICTECA_ANDROID_API_PORT="$api_port"
export COMICTECA_ANDROID_CLAVE="$clave"

if [ -z "${ADB:-}" ]; then
  if command -v adb >/dev/null 2>&1; then
    ADB="$(command -v adb)"
  else
    sdk="${AndroidSdkDirectory:-${ANDROID_HOME:-${ANDROID_SDK_ROOT:-}}}"
    if [ -n "$sdk" ] && [ -x "$sdk/platform-tools/adb" ]; then
      ADB="$sdk/platform-tools/adb"
    else
      echo "Falta adb; instala platform-tools o exporta ADB." >&2
      exit 1
    fi
  fi
fi
export ADB

config="src/Comicteca.App/appsettings.Local.json"
respaldo=""
if [ -f "$config" ]; then
  respaldo="$(mktemp)"
  cp "$config" "$respaldo"
fi

stack_pid=""
limpiar() {
  estado=$?
  if [ -n "$stack_pid" ]; then
    kill -TERM -- "-$stack_pid" 2>/dev/null || kill -TERM "$stack_pid" 2>/dev/null || true
    wait "$stack_pid" 2>/dev/null || true
  fi
  if [ -n "$respaldo" ] && [ -f "$respaldo" ]; then
    cp "$respaldo" "$config"
    rm -f "$respaldo"
  else
    rm -f "$config"
  fi
  exit "$estado"
}
trap limpiar EXIT INT TERM

echo "==> Compilando la API"
dotnet build src/Comicteca.Api/Comicteca.Api.csproj -c Release --nologo

echo "==> Arrancando la API local"
setsid bash "$dir/start.sh" >"$logs/android-start.log" 2>&1 < /dev/null &
stack_pid=$!

listo=0
for _ in $(seq 1 120); do
  if curl -fsS "http://127.0.0.1:$api_port/health" >/dev/null 2>&1; then
    listo=1
    break
  fi
  if ! kill -0 "$stack_pid" 2>/dev/null; then
    echo "La API de prueba se detuvo antes de estar lista." >&2
    cat "$logs/android-start.log" >&2 || true
    exit 1
  fi
  sleep 1
done
if [ "$listo" != "1" ]; then
  echo "La API de prueba no respondió a tiempo." >&2
  tail -40 "$logs/api-android.log" >&2 2>/dev/null || true
  exit 1
fi

echo "==> Generando la configuración local de prueba"
cat >"$config" <<JSON
{
  "Api": { "BaseUrl": "http://127.0.0.1:$api_port" },
  "Telemetria": { "OtlpEndpoint": "" }
}
JSON

sdk="${AndroidSdkDirectory:-${ANDROID_HOME:-${ANDROID_SDK_ROOT:-}}}"
java="${JavaSdkDirectory:-${JAVA_HOME:-}}"
argumentos=(-c Release -f net10.0-android --nologo)
if [ -n "$sdk" ]; then
  argumentos+=("-p:AndroidSdkDirectory=$sdk")
fi
if [ -n "$java" ]; then
  argumentos+=("-p:JavaSdkDirectory=$java")
fi

echo "==> Compilando el APK de prueba"
dotnet publish src/Comicteca.App/Comicteca.App.csproj "${argumentos[@]}"
apk="$(find src/Comicteca.App/bin/Release/net10.0-android -maxdepth 2 -name '*-Signed.apk' -print -quit)"
if [ -z "$apk" ] || [ ! -s "$apk" ]; then
  echo "No se generó el APK de prueba." >&2
  exit 1
fi

echo "==> Instalando el APK"
"$ADB" install -r "$apk" >/dev/null

echo "==> Conectando la API con adb reverse"
"$ADB" reverse "tcp:$api_port" "tcp:$api_port" >/dev/null

echo "==> Ejecutando la prueba e2e"
node "$dir/prueba-android.js" 2>&1 | tee "$logs/android-e2e.log"
