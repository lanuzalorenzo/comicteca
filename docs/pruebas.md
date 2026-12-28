# Cómo probar Comicteca en local

Esta guía reúne lo que se ejecuta antes de dar un cambio por bueno y cómo comprobar la pila local a mano. Lo que está probado y lo que no se resume en [`capacidades.md`](capacidades.md); aquí está el procedimiento.

## Requisitos

- .NET 10 SDK y un `GH_PACKAGES_TOKEN` con permiso `read:packages` para restaurar los paquetes `LL.*` desde GitHub Packages.
- Docker con Compose para la pila local (`api` y `web`).
- Node 22 y Chromium de Playwright para las pruebas de navegador (`tests/e2e`).
- Python 3 para los scripts de copia, restauración, sesión, rendimiento y comprobaciones de infraestructura.
- OpenSSL para el emisor OIDC local de la e2e con Entra ID.
- Solo si se compila la infraestructura preparada hace falta `bicep`; el CI descarga la versión fijada.
- Solo para Android: SDK de Android, JDK 21, `adb` y un emulador Android 15 (API 35) `google_apis` para la e2e; el núcleo (`Comicteca.App.Core`) se prueba sin emulador.

## 1. La suite automática

```bash
export GH_PACKAGES_TOKEN="<pat-read:packages>"
dotnet restore Comicteca.slnx
dotnet build Comicteca.slnx -c Release -warnaserror
dotnet test Comicteca.slnx -c Release --no-build
dotnet test tests/Comicteca.App.Tests/Comicteca.App.Tests.csproj -c Release
dotnet format Comicteca.slnx --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

Pasada local del 28 de diciembre de 2026: `Comicteca.Tests` 357 pruebas, `Comicteca.Client.Tests` 69 y `Comicteca.App.Tests` 261, todas en verde; formato y Gitleaks sin hallazgos.

- **`Comicteca.Tests`** cubre dominio, catálogo canónico, asociaciones `Tengo`/`Leido`, autenticación local, autenticación Entra ID de una cuenta (401/403 por firma, emisor, audiencia, caducidad, `oid` y `azp`), configuración fallida al arrancar, contrato de la API, mantenimiento e importación, conciliación y cuarentena, auditoría, controles compartidos, lectura en una conexión, proveedor SQLite/SQL Server, cadena de migraciones de SQL Server alineada con el modelo actual y validación de `ConfiguracionDatos`. Usa bases SQLite temporales y datos sintéticos propios: no toca la base local ni la colección real.
- **`Comicteca.Client.Tests`** cubre el contrato compartido entre web y Android; el CI mide su cobertura de línea con umbral del 80 %.
- **`Comicteca.App.Tests`** cubre el núcleo del cliente Android sin emulador, incluidos sesión local y Entra ID con doble de MSAL, SecureStorage, renovación y limpieza entre modos; el CI mide su cobertura de línea con umbral del 70 %.
- `dotnet format` y la compilación Release con `-warnaserror` son puerta obligatoria.
- Gitleaks escanea el historial completo. El hook local de Gitleaks sigue siendo obligatorio en cada clon.

### Comprobaciones de publicación y Azure preparado

El CI ejecuta estas comprobaciones sobre la web publicada y los scripts de la infraestructura preparada. Ninguna despliega nada:

```bash
# El publish sin valores escribe { } y el publish con valores escribe Modo: EntraId,
# Authority, ClientId y ApiScope en appsettings.Production.json y sus variantes comprimidas.
dotnet publish src/Comicteca.Web/Comicteca.Web.csproj -c Release --no-restore -o "$RUNNER_TEMP/publicada-vacia"
test "$(cat "$RUNNER_TEMP/publicada-vacia/wwwroot/appsettings.Production.json")" = "{ }"

Autenticacion__Authority="https://login.example.test/v2.0" \
Autenticacion__ClientId="00000000-0000-0000-0000-000000000000" \
Autenticacion__ApiScope="api://comicteca-api/acceso" \
  dotnet publish src/Comicteca.Web/Comicteca.Web.csproj -c Release --no-restore \
    -o "$RUNNER_TEMP/publicada-con"

./scripts/comprobar-web-publicada.sh "$RUNNER_TEMP/publicada-con" --exigir-sesion
./scripts/comprobar-web-publicada.sh "$RUNNER_TEMP/publicada-vacia"
python3 scripts/preparar-swa.py --autoprueba
python3 scripts/preparar-swa.py --publicado "$RUNNER_TEMP/publicada-con" --api-origin https://api.example.test
python3 scripts/medir-rendimiento.py --autoprueba
./scripts/humo-api-publicada.sh --autoprueba
python3 scripts/comprobar-nombres-iac.py --autoprueba
```

- Un publish con `-p:ExigirSesion=true` y sin valores falla con «ExigirSesion=true y no hay valores de sesión»; si falta uno de los tres valores, falla nombrando la clave ausente (`Falta Autenticacion__ClientId`).
- `comprobar-web-publicada.sh` revisa que el artefacto publicado solo lleve el registro público; con `--exigir-sesion` exige además los valores de sesión.
- `preparar-swa.py --autoprueba` comprueba la inyección de la API y los hashes de la CSP en el artefacto; `comprobar-nombres-iac.py --autoprueba` valida los nombres de los recursos de las plantillas.
- Si hay `bicep` instalado: `bicep build infra/main.bicep --outfile infra/main.json` debe terminar sin avisos. El CI instala la versión fijada, compila, y escanea `infra/main.json` con Trivy (`azure-arm`, `CRITICAL,HIGH` bloqueante). El archivo generado `infra/main.json` es artefacto de compilación y no se versiona.
- `scripts/comicteca-sesion`, `scripts/comicteca-bd` y `scripts/comicteca-tls` son de despliegue manual y no tocan Azure. `scripts/comicteca-bd` sí levanta un SQL Server 2025 desechable en Docker con TLS estricto y el emisor OIDC de prueba; se ejecutó en local el 28 de diciembre de 2026 y no está en el CI. `scripts/comicteca-tls` solo genera certificados locales de desarrollo.

## 2. Arrancar la pila local

La colección real no se versiona. Para una instalación real:

```bash
cp .env.example .env
# Rellena COMICTECA_CLAVE con una clave larga y aleatoria:
#   openssl rand -base64 48
# Coloca el CSV real en la ruta de COMICTECA_CSV (./.datos/coleccion.csv por defecto).
# Exporta GH_PACKAGES_TOKEN con read:packages para construir las imágenes.
docker compose up -d --build
```

- La web queda en `http://localhost:5077` (o `COMICTECA_WEB_PUERTO`). nginx sirve la web y reenvía `/api/` y `/health` a la API por la red de Compose.
- La API también escucha en `http://localhost:5094` (o `COMICTECA_API_PUERTO`) para el cliente Android en la red de casa.
- La base SQLite vive en el volumen `comicteca_datos` (`/data/comicteca.db`). El CSV real se monta en solo lectura como `/import/coleccion.csv`; la imagen de la API solo lleva el conjunto de demostración.
- Si la clave falta, la API no arranca en modo `Local`. Si el CSV montado no existe, el arranque falla.
- Comprobación rápida sin mostrar la clave:

```bash
curl -fsS http://localhost:5094/health
curl -fsS http://localhost:5077/health
curl -sS -o /dev/null -w '%{http_code}\n' http://localhost:5077/
curl -sS -o /dev/null -w '%{http_code}\n' http://localhost:5077/api/mi-coleccion   # 401
clave="$(grep '^COMICTECA_CLAVE=' .env | cut -d= -f2-)"
curl -fsS -H "Authorization: Bearer $clave" http://localhost:5077/api/mi-coleccion
```

La instalación diaria usa `Autenticacion:Modo=Local` por defecto. La API compara la clave local con SHA-256 en tiempo constante y emite la cuenta fija `propietario`; el login de la web valida la clave contra la API y la guarda en `localStorage` como `comicteca.clave`. El modo `EntraId` se configura con las claves de [`entra-id.md`](entra-id.md); si falta configuración o el modo es desconocido, la API no arranca y la web muestra la pantalla de configuración ausente.

## 3. Prueba de interfaz web

`tests/e2e/start.sh` arranca la API y la web en local con una base SQLite temporal y la clave de prueba `clave-e2e-local` (o `COMICTECA_CLAVE`). Usa los puertos 5077/5094 por defecto; para aislarla de la pila Docker se sobrescriben.

```bash
cd tests/e2e
npm ci
npx playwright install chromium

# En una terminal, con puertos y carpeta temporal aislados:
RUNNER_TEMP=/tmp/comicteca-e2e \
COMICTECA_WEB_PORT=16077 COMICTECA_API_PORT=16094 ./start.sh

# En otra:
COMICTECA_WEB_PORT=16077 COMICTECA_API_PORT=16094 node prueba-web.js
COMICTECA_WEB_PORT=16077 COMICTECA_API_PORT=16094 node prueba-privacidad.js
```

- `prueba-web.js` recorre el acceso con clave incorrecta y correcta, la persistencia de la clave, «Mi colección» paginada y filtrada, la búsqueda por EAN/ISBN con cámara simulada, el detalle de obra y los estados «Tengo»/«Leído», el Catálogo con alta, edición, baja e importación, la cuarentena, el diagnóstico, el aviso de privacidad, el cierre de sesión y cinco anchos de 320 a 1440 px. En la pasada local del 28 de diciembre de 2026: 171 comprobaciones en verde y 1 observada (la API no revoca una clave copiada tras cerrar sesión).
- `prueba-privacidad.js` comprueba el texto y los enlaces del aviso y su maquetación a 320, 375 y 1024 px desde la entrada sin sesión.

### Prueba de interfaz con Entra ID de prueba

El mismo arranque y la misma prueba cambian de modo con `COMICTECA_AUTH_MODE=EntraId`. `start.sh` genera un certificado HTTPS efímero con OpenSSL, levanta `tests/e2e/idp-prueba.js` en el puerto 5095 y configura la API y la web igual que con Entra ID salvo el emisor. `tests/e2e/emisor.json` es la única fuente de autoridad, audiencia, `scope`, client IDs y `oid`. La prueba usa el emisor local y no necesita tenant.

```bash
# Terminal 1:
cd tests/e2e
RUNNER_TEMP=/tmp/comicteca-e2e-entra COMICTECA_AUTH_MODE=EntraId ./start.sh

# Terminal 2:
cd tests/e2e
COMICTECA_AUTH_MODE=EntraId node prueba-web.js   # delega en prueba-entra.js
```

La prueba recorre inicio de sesión OIDC contra el emisor, token en el almacenamiento de sesión, diagnóstico, recarga, cierre, pantalla de configuración ausente y error de arranque, y los cinco anchos de 320 a 1440 px. En la pasada local del 28 de diciembre de 2026 termina con «PRUEBA DE INTERFAZ CON ENTRA ID: OK». No sustituye una prueba contra un tenant real.

### Cabeceras contra nginx

`prueba-cabeceras.js` valida las cabeceras y la CSP que sirve nginx en la pila Docker, además de que Blazor arranca bajo la CSP y la API responde 401 sin clave. Se ejecuta contra la web y la API de la pila local, en puertos aislados si hace falta:

```bash
docker compose up -d --build
COMICTECA_WEB=http://localhost:5077 COMICTECA_API=http://localhost:5094 \
  node tests/e2e/prueba-cabeceras.js
```

El archivo `docker/cabeceras.conf` define las cabeceras; la web usa `ApiBaseUrl: ""` y `connect-src 'self'`. No hay que tocar la CSP al cambiar de puerto o host. El perfil `docker/cabeceras.prod.conf` está preparado para el despliegue y no se ha probado contra un sitio desplegado.

## 4. Copia y restauración

La base vive en el volumen Docker `comicteca_datos`. Las copias van fuera del repositorio y no se versionan.

```bash
scripts/comicteca-copia                    # copia UTC 0600 en $HOME/copias/comicteca (0700)
scripts/comicteca-probar-restauracion \
  "$HOME/copias/comicteca/comicteca-<fecha>.db"   # restaura en un volumen limpio y compara huellas
scripts/comicteca-restaura <copia.db> --si # reemplaza la base del volumen, con confirmación
```

- `comicteca-copia` detiene la API un momento, consolida la base con la API de respaldo de SQLite, comprueba `PRAGMA integrity_check` y escribe el archivo con permisos `0600` en una carpeta `0700`.
- `comicteca-probar-restauracion` restaura la copia en un volumen limpio vacío, extrae la base viva y la restaurada, y compara integridad, número de filas y huella SHA-256 de cada tabla. No modifica la base viva.
- `comicteca-restaura` valida la copia antes de tocar nada y reemplaza la base del volumen; los cambios posteriores a la copia se pierden.
- `COMICTECA_VOLUMEN` permite indicar otro volumen Docker para las pruebas.
- Tras verificar, la copia debe guardarse fuera del equipo o en un destino privado con los mismos permisos. No se copia a Git ni a un repositorio público.
- Esta copia es de SQLite en local; el camino de copia o restauración de SQL Server/Azure SQL no está probado.

## 5. Cliente Android

El núcleo se compila y se prueba en Linux sin emulador:

```bash
dotnet test tests/Comicteca.App.Tests/Comicteca.App.Tests.csproj -c Release
```

El APK Release se compila con el SDK de Android y el JDK 21:

```bash
dotnet publish src/Comicteca.App/Comicteca.App.csproj -c Release -f net10.0-android
```

En el CI, `.github/workflows/android.yml` compila con una firma efímera y descarta el APK: no se publica ningún binario. El workflow `.github/workflows/android-e2e.yml` (manual y nocturno, fuera de los checks de PR) ejecuta la e2e en un emulador API 35. En el equipo local sin SDK de Android el APK no se pudo compilar el 28 de diciembre de 2026; el núcleo sí pasa sus 261 pruebas.

La prueba e2e local necesita un emulador API 35 `google_apis` arrancado, `adb` y las variables `AndroidSdkDirectory`/`JavaSdkDirectory` (o `ANDROID_HOME`/`JAVA_HOME`):

```bash
bash tests/e2e/android/run.sh
```

`tests/e2e/android/start.sh` arranca la API local sobre HTTP con una base temporal y la clave `clave-android-e2e`; `run.sh` escribe temporalmente `src/Comicteca.App/appsettings.Local.json` con `Api:BaseUrl = http://127.0.0.1:<puerto>`, compila e instala el APK, conecta el puerto con `adb reverse`, ejecuta `prueba-android.js` y restaura la configuración al terminar. No usa proveedores externos ni certificados. Si `prueba-android.js` falla, guarda en `RUNNER_TEMP` el árbol de accesibilidad completo, `dumpsys` de actividad, ventana, dispositivo y paquete, y logcat filtrado, con la clave redactada; el workflow los sube como artefactos. Para usar la app en un móvil de la red de casa, copia `src/Comicteca.App/appsettings.Local.example.json` a `appsettings.Local.json` (ignorado por Git) y pon la URL de la web local, por ejemplo `http://<ip-del-equipo>:5077`.

Para el modo Entra ID en Android, parte de `src/Comicteca.App/appsettings.json` (modo `Local` por defecto) y define en `appsettings.Local.json` las claves de [`entra-id.md`](entra-id.md): `Autenticacion:Modo=EntraId`, `Authority` HTTPS, `ClientId`, `ApiScope` y `Api:BaseUrl`. El client ID de Android se registra en `Android.props` a partir de `Android.props.example`; ambos están ignorados por Git. La sonda local de MSAL en Android usa el doble de `Comicteca.App.Tests`; el flujo real con navegador del sistema está pendiente de un dispositivo.

## 6. Checklist manual

- Arrancar la pila con un `.env` real y comprobar `/health`, la portada, el acceso con clave incorrecta y correcta, «Mi colección», el detalle de una obra, el Catálogo, la cuarentena, el diagnóstico y la privacidad.
- Comprobar que la base sobrevive a `docker compose down` (sin `-v`) y que `docker compose down -v` la borra y vuelve a sembrar desde el CSV al arrancar.
- Hacer una copia, restaurarla en un volumen limpio con `comicteca-probar-restauracion` y revisar permisos y fecha UTC.
- En Android, con un móvil real en la misma red: instalar el APK, entrar con la clave local, recorrer «Mi colección», detalle, Catálogo, cuarentena y privacidad, y probar el escáner con la cámara real.
- Con un tenant real de Entra ID, repetir login, diagnóstico, recarga, cierre, 401 sin token, 403 con otra cuenta y 403 con otro cliente en web y Android.
- Revisar que ningún archivo nuevo con datos reales, claves, valores de tenant o rutas locales quede en `git status`.

## 7. Problemas típicos

- **El puerto está ocupado.** Usa otros valores para `COMICTECA_WEB_PORT`/`COMICTECA_API_PORT` (pruebas web) o `COMICTECA_WEB_PUERTO`/`COMICTECA_API_PUERTO` (Docker), o para la pila entera. La prueba con Entra ID usa además `COMICTECA_IDP_PORT` (5095 por defecto).
- **La API no arranca.** En modo `Local`, comprueba que `Autenticacion__TokenLocal` o `COMICTECA_CLAVE` tiene valor y que el CSV montado existe. En modo `EntraId`, comprueba `Authority`, `Audience` y `CuentaPermitida`; `ClientesPermitidos` debe ser una lista (`:0`, `:1`) si se usa. Un modo desconocido o `ClientePermitido` también detienen el arranque a propósito.
- **La web muestra configuración ausente.** En `Local` falta `Api:BaseUrl` o la configuración esperada; en `EntraId` faltan `Authority`, `ClientId` o `ApiScope`, o `Authority` no es una URL HTTPS absoluta. `AuthoritiesConocidas` solo admite direcciones locales de prueba.
- **La web carga en blanco con 404 en `_framework`.** Al publicar, .NET 10 sirve el script de Blazor con huella; `index.html` debe llevar el marcador `#[.{fingerprint}]`. El servidor de desarrollo oculta el fallo, nginx no.
- **La lista no carga y la consola habla de CORS.** La web local debe entrar por un origen incluido en `Cors__AllowedOrigins` (`COMICTECA_WEB_URL`) y la API por el mismo origen a través de nginx. `prueba-cabeceras.js` comprueba que la CSP no nombra el puerto de la API.
- **La cámara web no abre por la IP de la red de casa.** `getUserMedia` exige contexto seguro (HTTPS o `localhost`). En HTTP por LAN usa el escáner de Android o la entrada manual del código.
- **Quiero empezar con la base limpia.** Detén la pila, elimina el volumen `comicteca_datos` (por ejemplo `docker compose down -v`) y vuelve a arrancar para sembrar desde el CSV montado. No lo hagas sin copia si hay datos que quieras conservar.

## 8. Límites de las pruebas

- La cobertura se mide en el contrato compartido y en el núcleo Android; la interfaz de Blazor no tiene pruebas de componente y se cubre con la e2e en Chromium.
- Safari, lectores de pantalla, cámara real en navegador y móviles físicos siguen sin probarse. Las pruebas de lector usan cámara simulada, permiso denegado o un escáner falso.
- El emulador Android ejecuta la e2e con la capa de red local (`adb reverse`); falta la prueba en un móvil físico, la tableta, la cámara real y el flujo MSAL real. En este equipo el APK no se pudo compilar por falta de Android SDK/JDK.
- La pila Docker se levanta y se prueba en local; el CI construye las imágenes, pasa Trivy sobre ellas y ejecuta la e2e web con la API y la web en procesos locales en modo `Local` y en modo `EntraId` con emisor de prueba.
- El modo `EntraId` no se ha probado contra un tenant real; los registros y el consentimiento de [`entra-id.md`](entra-id.md) no están creados.
- SQL Server se prueba en su configuración y en la cadena de migraciones sin servidor en el CI, y en local con el ensayo manual `scripts/comicteca-bd` sobre un contenedor SQL Server 2025 desechable el 28 de diciembre de 2026; no hay prueba de integración en CI, ni Azure SQL desplegado, ni copia/restauración de SQL Server probada.
- Los workflows `container-publish.yml` y `swa.yml` solo se han revisado estáticamente; no se han ejecutado contra Azure ni GHCR y no hay recursos desplegados desde el 28 de diciembre de 2026.
- Las migraciones y la recuperación de la colección real se validaron en local con SQLite y la copia/restauración descrita; la conciliación de la colección real y la retirada física de las tablas heredadas `Series` y `Tomos` siguen pendientes.
- No hay prueba de carga ni calibración real del límite de 120 peticiones por minuto; el CORS solo limita navegadores y el transporte en la red de casa es HTTP.
