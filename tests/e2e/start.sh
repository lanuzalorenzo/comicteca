#!/usr/bin/env bash
# Arranca la API y la web en local con una clave de acceso de prueba para la
# prueba de interfaz y los mantiene en primer plano: la acción browser-e2e
# cierra el grupo de procesos al terminar.
#
# La autenticación no se puede apagar: la API exige Autenticacion:TokenLocal.
# La clave viaja por variable de entorno, no en el repositorio.
set -euo pipefail

dir="$(cd "$(dirname "$0")" && pwd)"
raiz="$(cd "$dir/../.." && pwd)"
logs="${RUNNER_TEMP:-/tmp}"

web_port="${COMICTECA_WEB_PORT:-5077}"
api_port="${COMICTECA_API_PORT:-5094}"
clave="${COMICTECA_CLAVE:-clave-e2e-local}"

base_datos="$logs/comicteca-e2e.db"
rm -f "$base_datos" "$base_datos-shm" "$base_datos-wal"

export ConnectionStrings__Comicteca="Data Source=$base_datos"
export Datos__RutaCsv="$dir/coleccion-e2e.csv"
export Autenticacion__TokenLocal="$clave"
export Cors__AllowedOrigins__0="http://localhost:$web_port"

cd "$raiz"

# Production a propósito: la prueba recorre la configuración que se despliega.
ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="http://localhost:$api_port" \
  dotnet run --project src/Comicteca.Api -c Release --no-build --no-launch-profile >"$logs/api.log" 2>&1 &

ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="http://localhost:$web_port" \
  dotnet run --project src/Comicteca.Web -c Release --no-build --no-launch-profile >"$logs/web.log" 2>&1 &

wait
