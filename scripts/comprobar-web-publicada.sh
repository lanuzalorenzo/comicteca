#!/usr/bin/env bash
# Comprueba lo que la web generada en local entrega al navegador. Todo lo que
# hay en wwwroot lo lee cualquiera con el inspector: la configuración de la web
# no lleva secretos y la clave de acceso vive solo en el almacenamiento del
# navegador, nunca en el artefacto.
#
# Uso: scripts/comprobar-web-publicada.sh <directorio-generado>
set -euo pipefail

raiz="${1:-}"
[ -n "$raiz" ] || { echo "Uso: $0 <directorio-generado>" >&2; exit 2; }
[ -d "$raiz/wwwroot" ] || { echo "No hay wwwroot en «$raiz»: no parece la web generada." >&2; exit 1; }

fallos=0
comprobaciones=0
ok() { comprobaciones=$((comprobaciones + 1)); echo "ok - $1"; }
fallo() { fallos=$((fallos + 1)); echo "FALLO: $1" >&2; }

# La única clave que la web lee del navegador es la base de la API. Sin valor
# apunta al mismo origen (el nginx local); nunca se incrusta una clave local.
PERMITIDAS=" ApiBaseUrl "

revisar_config() {
    local archivo="$1" nombre="$2" claves clave sobran credenciales
    if [ ! -f "$archivo" ]; then
        fallo "falta $nombre en lo publicado"
        return
    fi

    claves="$(grep -oE '"[^"]*"[[:space:]]*:' "$archivo" | sed 's/[[:space:]]*:$//; s/^"//; s/"$//' | sort -u || true)"
    sobran=""
    for clave in $claves; do
        case "$PERMITIDAS" in
            *" $clave "*) ;;
            *) sobran="$sobran $clave" ;;
        esac
    done
    if [ -n "$sobran" ]; then
        fallo "$nombre publica claves fuera del registro:$sobran"
    else
        ok "$nombre solo lleva claves públicas permitidas"
    fi

    credenciales="$(grep -oiE 'secret|password|contrase[a-z]*|clave|token|accountkey|connectionstring' "$archivo" | sort -u | tr '\n' ' ' || true)"
    if [ -n "$credenciales" ]; then
        fallo "$nombre nombra una credencial: $credenciales"
    else
        ok "$nombre no nombra credenciales"
    fi
}

revisar_config "$raiz/wwwroot/appsettings.json" "appsettings.json"

if [ -e "$raiz/wwwroot/appsettings.Development.json" ]; then
    fallo "se publicó appsettings.Development.json"
else
    ok "appsettings.Development.json no está en el artefacto"
fi

if [ -e "$raiz/wwwroot/appsettings.Production.json" ]; then
    fallo "se publicó appsettings.Production.json"
else
    ok "appsettings.Production.json no está en el artefacto"
fi

# Se buscan las cabeceras literales y las extensiones de llave.
inicio="-----BEGIN"
fin="PRIVATE KEY-----"
llaves="$(find "$raiz/wwwroot" -type f \( -iname '*.pfx' -o -iname '*.p12' -o -iname '*.jks' \
    -o -iname '*.keystore' -o -iname '*.key' -o -iname '*.pem' -o -iname '*.der' \) -print || true)"
if [ -n "$llaves" ]; then
    fallo "hay archivos con extensión de llave en wwwroot: $(printf '%s' "$llaves" | tr '\n' ' ')"
elif grep -rla -e "$inicio RSA $fin" \
    -e "$inicio EC $fin" \
    -e "$inicio DSA $fin" \
    -e "$inicio OPENSSH $fin" \
    -e "$inicio ENCRYPTED $fin" \
    -e "$inicio $fin" \
    -e "$inicio PGP PRIVATE KEY BLOCK-----" "$raiz/wwwroot" >/dev/null 2>&1; then
    fallo "hay una llave privada en wwwroot"
else
    ok "sin llaves privadas en wwwroot"
fi

echo "$comprobaciones comprobaciones correctas, $fallos fallos"
[ "$fallos" -eq 0 ]
