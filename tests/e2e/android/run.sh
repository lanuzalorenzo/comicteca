#!/usr/bin/env bash
# Orquesta la prueba e2e de Android en local o en el CI:
#  1. compila la API y arranca API + emisor OIDC de prueba sobre HTTPS;
#  2. genera una configuración local de prueba y compila el APK;
#  3. instala la CA efímera en el emulador y el APK;
#  4. conecta los puertos con adb reverse y ejecuta la prueba;
#  5. limpia los procesos y restaura la configuración local al terminar.
#
# Requiere un emulador Android 15 (API 35) userdebug/google_apis ya arrancado,
# con adb root disponible, y AndroidSdkDirectory/JavaSdkDirectory o
# ANDROID_HOME/JAVA_HOME apuntando al SDK y al JDK 21.
set -euo pipefail

dir="$(cd "$(dirname "$0")" && pwd)"
e2e="$(cd "$dir/.." && pwd)"
raiz="$(cd "$e2e/../.." && pwd)"
logs="${RUNNER_TEMP:-/tmp}"
export RUNNER_TEMP="$logs"

api_port="${COMICTECA_ANDROID_API_PORT:-5194}"
idp_port="${COMICTECA_ANDROID_IDP_PORT:-5195}"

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

valor() {
  node -p "require('$e2e/emisor.json').$1"
}

cliente_android="$(valor clientIdAndroid)"
scope="$(valor scope)"
ruta_authority="$(node -e "const e=require('$e2e/emisor.json'); const u=new URL(e.authority); console.log(u.pathname.replace(/\/$/, ''));")"
authority="https://127.0.0.1:$idp_port$ruta_authority"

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

echo "==> Arrancando API y emisor de prueba"
setsid bash "$dir/start.sh" >"$logs/android-start.log" 2>&1 < /dev/null &
stack_pid=$!

ca="$logs/ca-android-e2e.pem"
listo=0
for _ in $(seq 1 120); do
  if [ -s "$ca" ] \
    && curl -fsS --cacert "$ca" "https://127.0.0.1:$api_port/health" >/dev/null 2>&1 \
    && curl -fsS --cacert "$ca" "$authority/.well-known/openid-configuration" >/dev/null 2>&1; then
    listo=1
    break
  fi
  if ! kill -0 "$stack_pid" 2>/dev/null; then
    echo "La pila de prueba se detuvo antes de estar lista." >&2
    cat "$logs/android-start.log" >&2 || true
    exit 1
  fi
  sleep 1
done
if [ "$listo" != "1" ]; then
  echo "La API o el emisor de prueba no respondieron a tiempo." >&2
  tail -40 "$logs/api-android.log" >&2 2>/dev/null || true
  tail -40 "$logs/idp-android.log" >&2 2>/dev/null || true
  exit 1
fi

echo "==> Generando la configuración local de prueba"
cat >"$config" <<JSON
{
  "Autenticacion": {
    "Authority": "$authority",
    "ClientId": "$cliente_android",
    "ApiScope": "$scope",
    "ValidarAuthority": false
  },
  "Api": { "BaseUrl": "https://127.0.0.1:$api_port" },
  "Telemetria": { "OtlpEndpoint": "" }
}
JSON

sdk="${AndroidSdkDirectory:-${ANDROID_HOME:-${ANDROID_SDK_ROOT:-}}}"
java="${JavaSdkDirectory:-${JAVA_HOME:-}}"
argumentos=(-c Release -f net10.0-android "-p:AndroidClientId=$cliente_android" --nologo)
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

echo "==> Instalando la CA de prueba en el emulador"
bash "$dir/confiar-ca.sh"

echo "==> Instalando el APK"
"$ADB" install -r "$apk" >/dev/null

echo "==> Conectando la API y el emisor con adb reverse"
"$ADB" reverse "tcp:$api_port" "tcp:$api_port" >/dev/null
"$ADB" reverse "tcp:$idp_port" "tcp:$idp_port" >/dev/null

echo "==> Ejecutando la prueba e2e"
COMICTECA_ANDROID_LIMPIAR_CHROME="${COMICTECA_ANDROID_LIMPIAR_CHROME:-1}" \
  node "$dir/prueba-android.js" 2>&1 | tee "$logs/android-e2e.log"
