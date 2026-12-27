#!/usr/bin/env bash
# Arranca la API sobre HTTP local con una base temporal y la clave de acceso
# de prueba para la prueba de interfaz de Android. La app se conecta por
# adb reverse a 127.0.0.1, sin certificados ni proveedor externo.
set -euo pipefail

dir="$(cd "$(dirname "$0")" && pwd)"
e2e="$(cd "$dir/.." && pwd)"
raiz="$(cd "$e2e/../.." && pwd)"
logs="${RUNNER_TEMP:-/tmp}"

api_port="${COMICTECA_ANDROID_API_PORT:-5194}"
clave="${COMICTECA_ANDROID_CLAVE:-clave-android-e2e}"

base_datos="$logs/comicteca-android-e2e.db"
rm -f "$base_datos" "$base_datos-shm" "$base_datos-wal"
export ConnectionStrings__Comicteca="Data Source=$base_datos"
export Datos__RutaCsv="$e2e/coleccion-e2e.csv"
export Autenticacion__TokenLocal="$clave"

cd "$raiz"

# Production a propósito: la prueba recorre la configuración que se despliega.
ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="http://127.0.0.1:$api_port" \
  dotnet run --project src/Comicteca.Api -c Release --no-build --no-launch-profile >"$logs/api-android.log" 2>&1 &

wait
