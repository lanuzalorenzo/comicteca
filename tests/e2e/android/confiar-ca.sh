#!/usr/bin/env bash
# Instala la CA de la prueba en el almacén de sistema del emulador Android 15.
#
# Desde Android 14 el almacén que usan las apps vive en el APEX de Conscrypt
# (`/apex/com.android.conscrypt/cacerts`) y no en `/system/etc/security/cacerts`.
# Se copia el almacén a `/data/local/tmp/cacerts`, se añade la CA, se monta
# encima del APEX con un bind mount y se reinicia el framework para que las
# apps lean el almacén nuevo. Solo se usa en el emulador de prueba; ni el APK
# ni la configuración de producción cambian su confianza TLS.
set -euo pipefail

logs="${RUNNER_TEMP:-/tmp}"
ca="$logs/ca-android-e2e.pem"
adb="${ADB:-adb}"
serial="${ANDROID_SERIAL:-}"

adb_cmd() {
  if [ -n "$serial" ]; then
    "$adb" -s "$serial" "$@"
  else
    "$adb" "$@"
  fi
}

if [ ! -s "$ca" ]; then
  echo "Falta $ca; arranca antes tests/e2e/android/start.sh." >&2
  exit 1
fi

adb_cmd root >/dev/null 2>&1 || true
adb_cmd wait-for-device
for _ in $(seq 1 30); do
  if [ "$(adb_cmd shell id -u 2>/dev/null | tr -d '\r')" = "0" ]; then
    break
  fi
  sleep 1
done
[ "$(adb_cmd shell id -u 2>/dev/null | tr -d '\r')" = "0" ] || {
  echo "adb no es root; hace falta una imagen userdebug/google_apis del emulador." >&2
  exit 1
}

hash="$(openssl x509 -in "$ca" -subject_hash_old -noout)"
nombre="$hash.0"
destino="/apex/com.android.conscrypt/cacerts/$nombre"
origen="/data/local/tmp/cacerts"
sha_local="$(sha256sum "$ca" | awk '{print $1}')"

inode_apex="$(adb_cmd shell "stat -c %i /apex/com.android.conscrypt/cacerts 2>/dev/null" | tr -d '\r' || true)"
inode_origen="$(adb_cmd shell "stat -c %i $origen 2>/dev/null" | tr -d '\r' || true)"
montado=0
if [ -n "$inode_apex" ] && [ "$inode_apex" = "$inode_origen" ]; then
  montado=1
fi

if [ "$montado" = "1" ] && adb_cmd shell "test -s $destino" >/dev/null 2>&1; then
  sha_remoto="$(adb_cmd shell "sha256sum $destino 2>/dev/null" | awk '{print $1}' | tr -d '\r' || true)"
  if [ "$sha_remoto" = "$sha_local" ]; then
    echo "CA ya instalada en $destino"
    exit 0
  fi
fi

if [ "$montado" = "0" ]; then
  adb_cmd shell "rm -rf $origen && mkdir -p $origen"
  adb_cmd shell "cp /apex/com.android.conscrypt/cacerts/* $origen/"
fi

adb_cmd push "$ca" "$origen/$nombre" >/dev/null
adb_cmd shell "chown root:root $origen; chmod 755 $origen; chown root:root $origen/$nombre; chmod 644 $origen/$nombre"
# SELinux tiene que ver el almacén como el de sistema: si el directorio queda
# etiquetado como shell_data_file, system_server no puede listarlo y zygote cae.
adb_cmd shell "chcon -R u:object_r:system_security_cacerts_file:s0 $origen"

if [ "$montado" = "0" ]; then
  adb_cmd shell "mount --bind $origen /apex/com.android.conscrypt/cacerts"
fi

inode_apex="$(adb_cmd shell "stat -c %i /apex/com.android.conscrypt/cacerts 2>/dev/null" | tr -d '\r' || true)"
inode_origen="$(adb_cmd shell "stat -c %i $origen 2>/dev/null" | tr -d '\r' || true)"
[ -n "$inode_apex" ] && [ "$inode_apex" = "$inode_origen" ] || {
  echo "No se pudo montar $origen sobre /apex/com.android.conscrypt/cacerts." >&2
  exit 1
}
[ "$(adb_cmd shell "sha256sum $destino 2>/dev/null" | awk '{print $1}' | tr -d '\r')" = "$sha_local" ] || {
  echo "La CA no quedó visible en $destino." >&2
  exit 1
}

# El framework lee el almacén al arrancar: se reinicia para que lo cargue.
adb_cmd shell stop
sleep 2
adb_cmd shell start
listo() {
  estado="$(adb_cmd shell "getprop sys.boot_completed; service check window; service check activity; service check package" 2>/dev/null | tr -d '\r' | tr '\n' ' ')"
  case "$estado" in
    *"1 Service window: found Service activity: found Service package: found"*)
      ;;
    *)
      return 1
      ;;
  esac
  [ "$(adb_cmd shell getprop init.svc.bootanim 2>/dev/null | tr -d '\r')" = "stopped" ] || return 1
  adb_cmd shell "dumpsys activity activities" 2>/dev/null \
    | grep -qE 'topResumedActivity=|ResumedActivity:' || return 1
}
for _ in $(seq 1 90); do
  if listo; then
    break
  fi
  sleep 2
done
listo || {
  echo "El emulador no terminó de arrancar tras instalar la CA." >&2
  exit 1
}
echo "CA instalada en $destino"
