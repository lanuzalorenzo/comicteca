#!/usr/bin/env bash
# Arranca la API y la web en local para la prueba de interfaz y los mantiene
# en primer plano: la acción browser-e2e cierra el grupo de procesos al
# terminar.
#
# Por defecto usa la clave local de la instalación. Con
# COMICTECA_AUTH_MODE=EntraId arranca además un emisor OIDC de prueba sobre
# HTTPS con un certificado efímero y apunta la API a él por JWKS, igual que
# con Entra ID. La autenticación no se puede apagar en ningún modo y la clave
# de prueba viaja por entorno, no en el repositorio.
set -euo pipefail

dir="$(cd "$(dirname "$0")" && pwd)"
raiz="$(cd "$dir/../.." && pwd)"
logs="${RUNNER_TEMP:-/tmp}"

web_port="${COMICTECA_WEB_PORT:-5077}"
api_port="${COMICTECA_API_PORT:-5094}"
modo="${COMICTECA_AUTH_MODE:-Local}"

base_datos="$logs/comicteca-e2e.db"
rm -f "$base_datos" "$base_datos-shm" "$base_datos-wal"

export ConnectionStrings__Comicteca="Data Source=$base_datos"
export Datos__RutaCsv="$dir/coleccion-e2e.csv"
export Cors__AllowedOrigins__0="http://localhost:$web_port"

cd "$raiz"

if [ "$modo" = "EntraId" ]; then
    valor() {
        node -p "require('$dir/emisor.json').$1"
    }

    idp_port="${COMICTECA_IDP_PORT:-5095}"
    autoridad="$(IDP_PORT="$idp_port" node -e "const e=require('$dir/emisor.json'); const u=new URL(e.authority); u.port=process.env.IDP_PORT; console.log(u.toString().replace(/\/$/, ''));")"
    audiencia="$(valor audience)"
    cuenta="$(valor cuenta)"
    cliente_web="$(valor clientId)"

    certificado="$logs/emisor-e2e.pem"
    clave="$logs/emisor-e2e.key"
    openssl req -x509 -newkey rsa:2048 -nodes -sha256 -days 2 \
      -keyout "$clave" -out "$certificado" -subj "/CN=127.0.0.1" \
      -addext "subjectAltName=IP:127.0.0.1" >/dev/null 2>&1

    # El bundle del sistema más el certificado del emisor: el .NET de la API lo
    # confía para leer el descubrimiento y el JWKS, y no se añade otra confianza.
    sistema=/etc/ssl/certs/ca-certificates.crt
    [ -f "$sistema" ] || sistema=/etc/pki/tls/certs/ca-bundle.crt
    [ -f "$sistema" ] || sistema=/etc/ssl/cert.pem
    bundle="$logs/ca-emisor-e2e.pem"
    cat "$sistema" "$certificado" >"$bundle"
    export SSL_CERT_FILE="$bundle"

    export Autenticacion__Modo="EntraId"
    export Autenticacion__Authority="$autoridad"
    export Autenticacion__Audience="$audiencia"
    export Autenticacion__CuentaPermitida="$cuenta"
    export Autenticacion__ClientesPermitidos__0="$cliente_web"

    export COMICTECA_WEB_ORIGIN="http://localhost:$web_port"
    IDP_CERT="$certificado" IDP_CLAVE="$clave" node "$dir/idp-prueba.js" >"$logs/idp.log" 2>&1 &
else
    export Autenticacion__Modo="Local"
    export Autenticacion__TokenLocal="${COMICTECA_CLAVE:-clave-e2e-local}"
fi

# Production a propósito: la web no debe caer a configuración de desarrollo. La
# prueba intercepta appsettings para apuntar a la API local y, en modo EntraId,
# inyectar el emisor de prueba con el mismo contrato que el despliegue.
ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="http://localhost:$api_port" \
  dotnet run --project src/Comicteca.Api -c Release --no-build --no-launch-profile >"$logs/api.log" 2>&1 &

ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="http://localhost:$web_port" \
  dotnet run --project src/Comicteca.Web -c Release --no-build --no-launch-profile >"$logs/web.log" 2>&1 &

wait
