#!/usr/bin/env bash
# Arranca el emisor OIDC de prueba y la API sobre HTTPS para la prueba de
# interfaz de Android y los mantiene en primer plano. El emulador confía en la
# CA efímera a través de su almacén de sistema; el APK no cambia su
# configuración de seguridad.
set -euo pipefail

dir="$(cd "$(dirname "$0")" && pwd)"
e2e="$(cd "$dir/.." && pwd)"
raiz="$(cd "$e2e/../.." && pwd)"
logs="${RUNNER_TEMP:-/tmp}"

valor() {
  node -p "require('$e2e/emisor.json').$1"
}

api_port="${COMICTECA_ANDROID_API_PORT:-5194}"
idp_port="${COMICTECA_ANDROID_IDP_PORT:-5195}"

autoridad="$(COMICTECA_IDP_PORT="$idp_port" node -e "const e=require('$e2e/emisor.json'); const u=new URL(e.authority); u.port=process.env.COMICTECA_IDP_PORT; console.log(u.toString().replace(/\/$/, ''));")"
audiencia="$(valor audience)"
cuenta="$(valor cuenta)"
cliente_web="$(valor clientId)"
cliente_android="$(valor clientIdAndroid)"

ca="$logs/ca-android-e2e.pem"
ca_clave="$logs/ca-android-e2e.key"
certificado="$logs/emisor-android-e2e.pem"
clave="$logs/emisor-android-e2e.key"

# CA y certificado de servidor separados, como en un despliegue real: el
# emulador confía en la CA y los servidores presentan el certificado de
# 127.0.0.1 firmado por ella.
if [ ! -s "$ca" ] || [ ! -s "$ca_clave" ] || [ ! -s "$certificado" ] || [ ! -s "$clave" ] \
  || ! openssl x509 -in "$certificado" -checkend 3600 -noout >/dev/null 2>&1 \
  || ! openssl verify -CAfile "$ca" "$certificado" >/dev/null 2>&1; then
  openssl req -x509 -newkey rsa:2048 -nodes -sha256 -days 30 \
    -keyout "$ca_clave" -out "$ca" -subj "/CN=Comicteca Android E2E CA" \
    -addext "basicConstraints=critical,CA:TRUE" \
    -addext "keyUsage=critical,keyCertSign,cRLSign" >/dev/null 2>&1

  openssl req -newkey rsa:2048 -nodes -sha256 \
    -keyout "$clave" -out "$logs/emisor-android-e2e.csr" \
    -subj "/CN=127.0.0.1" >/dev/null 2>&1

  cat >"$logs/emisor-android-e2e.ext" <<'EXT'
basicConstraints=CA:FALSE
keyUsage=critical,digitalSignature,keyEncipherment
extendedKeyUsage=serverAuth
subjectAltName=IP:127.0.0.1
EXT

  openssl x509 -req -in "$logs/emisor-android-e2e.csr" \
    -CA "$ca" -CAkey "$ca_clave" -CAcreateserial \
    -out "$certificado" -days 2 -sha256 \
    -extfile "$logs/emisor-android-e2e.ext" >/dev/null 2>&1
fi

# El bundle del sistema más la CA del emisor: el .NET de la API lo confía para
# leer el descubrimiento y el JWKS, y no se añade otra confianza.
sistema=/etc/ssl/certs/ca-certificates.crt
[ -f "$sistema" ] || sistema=/etc/pki/tls/certs/ca-bundle.crt
[ -f "$sistema" ] || sistema=/etc/ssl/cert.pem
bundle="$logs/ca-emisor-android-e2e.pem"
cat "$sistema" "$ca" >"$bundle"
export SSL_CERT_FILE="$bundle"

base_datos="$logs/comicteca-android-e2e.db"
rm -f "$base_datos" "$base_datos-shm" "$base_datos-wal"
export ConnectionStrings__Comicteca="Data Source=$base_datos"
export Datos__RutaCsv="$e2e/coleccion-e2e.csv"
export Autenticacion__Authority="$autoridad"
export Autenticacion__Audience="$audiencia"
export Autenticacion__CuentaPermitida="$cuenta"
export Autenticacion__ClientesPermitidos__0="$cliente_web"
export Autenticacion__ClientesPermitidos__1="$cliente_android"

cd "$raiz"

export COMICTECA_IDP_PORT="$idp_port"
IDP_CERT="$certificado" IDP_CLAVE="$clave" node "$e2e/idp-prueba.js" >"$logs/idp-android.log" 2>&1 &

# Production a propósito: la prueba recorre la configuración que se despliega.
ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="https://127.0.0.1:$api_port" \
  ASPNETCORE_Kestrel__Certificates__Default__Path="$certificado" \
  ASPNETCORE_Kestrel__Certificates__Default__KeyPath="$clave" \
  dotnet run --project src/Comicteca.Api -c Release --no-build --no-launch-profile >"$logs/api-android.log" 2>&1 &

wait
