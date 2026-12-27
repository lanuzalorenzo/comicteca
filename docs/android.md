# Cliente Android

El cliente Android es un corte vertical en **Parcial**: compila y se prueba en el CI, el APK firmado se instaló y abrió en el emulador el 28 de noviembre de 2026, y el 22 de diciembre de 2026 se validó en el emulador la prueba e2e completa contra el emisor OIDC de prueba —54 comprobaciones, incluidas las pantallas con sesión y la cuarentena— y se añadió el workflow aparte `.github/workflows/android-e2e.yml` (manual y nocturno, fuera de los checks de PR); faltan el login con la cuenta real y la prueba en un móvil físico. El lote del 25 de diciembre añadió la pantalla de Biblioteca, «Lo tengo», la búsqueda por código y el lector local con `ZXing.Net.Maui.Controls` 0.10.4, permiso `CAMERA` pedido solo al pulsar «Escanear» y caída a entrada manual; las 219 pruebas del núcleo quedaron en verde y el APK Release con AOT/trimming compiló sin errores ni avisos en local. El lote del 26 de diciembre adapta el cliente al modelo de catálogo canónico y estados de cuenta: `InicioPage` pasa a ser «Mi colección», `SeriePage` se sustituye por `ObraPage` con «Tengo» y «Leído» independientes, la Biblioteca queda como Catálogo de administración sin «Lo tengo» ni alta libre, y la búsqueda por EAN/ISBN y el escáner siguen visibles de entrada; el lote añade fuentes externas, procedencia, sincronización, conflictos y mapeos en `BibliotecaViewModel`, `ClienteApi` y el XAML de `BibliotecaPage`, y el núcleo suma **245 pruebas en verde** el 27 de diciembre de 2026; ese día se compiló el APK del modelo nuevo con el SDK de Android y el JDK 21 y la e2e Android se ejecutó en el emulador API 35 con **84 comprobaciones en verde**, incluido el rediseño con la capa de identidad 2.3.0, el menú superpuesto, la pantalla de Privacidad y los filtros y fuentes plegables. El cliente sigue **Parcial** y lo que falta está al final.

## Alcance

- Entra y sale con Entra ID mediante MSAL.NET, navegador del sistema y PKCE.
- «Mi colección» es la portada: lista por obra y editorial los grupos derivados del Catálogo y los estados de la cuenta, de 24 en 24, con recuento global de «Tengo» y «Leído», filtros de editorial y texto en servidor y un botón para abrir el detalle de la obra. No existe alta libre de series ni tomos: se retiraron «Nueva serie», el alta, la edición y las bajas de serie y tomo.
- La portada muestra visibles de entrada la búsqueda por EAN/ISBN y el botón «Escanear»; si la ficha no está en el Catálogo lo explica y ofrece abrir el Catálogo con ese código. La ficha encontrada muestra sus estados «Tengo» y «Leído» como botones independientes y un enlace para abrir la obra.
- El detalle de obra (`ObraPage`) carga `GET /api/mi-coleccion/{obraId}?editorial=` y muestra todas las fichas de esa obra y editorial con sus estados «Tengo» y «Leído» independientes; cambiar uno no elimina el otro, se permite «Leído» sin «Tengo», y desmarcar los dos elimina la asociación sin tocar el Catálogo. Vuelve a «Mi colección».
- La pantalla de Biblioteca queda como **Catálogo** de administración, separada de la colección: lista y busca fichas de 24 en 24, abre la ficha y permite crear, editar, borrar con confirmación e importar un CSV con errores por fila, campo y motivo; ya no muestra «Lo tengo» ni añade fichas a la colección. La importación se pega como texto CSV —no usa selector de archivo del sistema—, con la misma cabecera `Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan` que la web y la API, muestra el 400 `ValidationProblem` por campo y recarga sin filtros de código ni número.
- La búsqueda por código EAN/ISBN normalizado está en «Mi colección» y en el Catálogo, con la misma normalización y validación que la web; el catálogo responde con la ficha y sus estados actuales.
- El lector de códigos de la pantalla de búsqueda pide `CAMERA` solo al pulsar «Escanear», lee en el dispositivo y alimenta la búsqueda; no envía vídeo ni fotogramas a la API ni a terceros, no guarda imágenes y, si el permiso se deniega, no hay cámara o la lectura falla, muestra el motivo y permite teclear el código a mano. Usa `ZXing.Net.Maui.Controls` 0.10.4 (MIT), registrado con `UseBarcodeReader()`: la página modal `EscanerPage` monta `CameraBarcodeReaderView` con EAN-13, EAN-8, UPC-A y UPC-E, normaliza el resultado con `Validacion.NormalizarCodigo` y detiene la detección al leer, cancelar o cerrar. El flujo que usa el código vive en `Comicteca.App.Core` detrás de `IEscannerDeCodigo`, para probarlo con un escáner falso; la vista de cámara, el permiso y el adaptador `EscanerDeCodigoAndroid` viven en `Comicteca.App`. Escanear solo busca y confirma: nunca crea un tomo ni una ficha.
- La cuarentena se abre desde el botón «Cuarentena» del inicio en una pantalla propia, separada de la colección y de la Biblioteca: lista las filas «sin conciliar» en solo lectura con carga, error con reintento, sesión, lista vacía, marca, detalle y código, sin acciones de editar, borrar, crear ni enlazar.
- Pide páginas de 24 al servidor y filtra por editorial y texto en la API; cambiar cualquiera de los dos reinicia la página.
- Cabecera y pie de identidad en todas las pantallas: marca, nombre, sesión y cierre; pie con marca, nombre y copyright.
- Mismos estados y mensajes que la web: carga, error con reintento, obra o ficha que ya no existe, vacío, validaciones y confirmaciones.
- Nada de género: el modelo no lo tiene y la exportación tampoco. El filtro es editorial y texto.
- Guarda el token en SecureStorage y lo renueva en silencio.
- Comprueba `/health` al arrancar y enseña un aviso si no hay conexión.
- Tiene una pantalla de diagnóstico sin secretos.

No sustituye a la web: consume la misma API, el mismo registro de Entra ID y el mismo contrato en `Comicteca.Client`.

## Proyectos

| Ruta | Qué contiene |
|---|---|
| `src/Comicteca.Client` | DTOs, rutas, formato, validación y presentación compartidos con la web: «Mi colección», detalle de obra, Catálogo, estados de cuenta y búsqueda por código; el filtrado y el corte los hace la API |
| `src/Comicteca.App.Core` | Cliente HTTP, sesión, ViewModels de «Mi colección», detalle de obra, cuarentena y Catálogo, búsqueda por código, interfaz de escáner, telemetría y registro. `net10.0`, sin MAUI; se prueba en Linux |
| `src/Comicteca.App` | XAML, MSAL, SecureStorage, manifiesto, permiso de cámara, lector con `ZXing.Net.Maui.Controls` 0.10.4 y arranque. `net10.0-android` |
| `tests/Comicteca.App.Tests` | xUnit, coverlet y un servidor HTTP falso: unitarios y de integración sin emulador |

El proyecto Android no está en `Comicteca.slnx`. Su CI es `.github/workflows/android.yml` y la e2e de emulador vive en `.github/workflows/android-e2e.yml`, separada para no bloquear las PR; el CI de la web no instala el workload de Android.

## Requisitos

- .NET 10 SDK y el workload `maui-android`:

  ```bash
  dotnet workload install maui-android
  ```

- Android SDK con la plataforma 36 y las build-tools que pide el workload.
- JDK 17 o 21. El JDK 25 de esta máquina no sirve: el SDK de Android valida la instalación y no encuentra `jar`.

  ```bash
  # Variables que usa el SDK de Android
  export AndroidSdkDirectory="$HOME/Android/Sdk"
  export JavaSdkDirectory="/ruta/al/jdk-21"
  ```

## Configuración local

El repositorio solo lleva marcadores. Los valores reales se escriben en dos archivos ignorados por Git:

1. `src/Comicteca.App/appsettings.Local.json`, copia de `appsettings.Local.example.json`:

   ```json
   {
     "Autenticacion": {
       "Authority": "https://login.microsoftonline.com/<tenant-id>/v2.0",
       "ClientId": "<client-id-del-cliente-android>",
       "ApiScope": "api://comicteca-api/acceso"
     },
     "Api": {
       "BaseUrl": "https://<api>"
     },
     "Telemetria": {
       "OtlpEndpoint": ""
     }
   }
   ```

2. `src/Comicteca.App/Android.props`, copia de `Android.props.example`, con el mismo client ID:

   ```xml
   <Project>
     <PropertyGroup>
       <AndroidClientId><client-id-del-cliente-android></AndroidClientId>
     </PropertyGroup>
   </Project>
   ```

El client ID tiene que coincidir en los dos sitios: el valor de `Android.props` genera el esquema `msal<client-id>://auth` del manifiesto y el de `appsettings.Local.json` configura MSAL. El APK se compila con el archivo incrustado: después de cambiarlo hay que volver a compilar.

Si falta cualquiera de `Autenticacion:Authority`, `Autenticacion:ClientId`, `Autenticacion:ApiScope` o `Api:BaseUrl`, la aplicación no monta la lista: muestra una pantalla que nombra las claves que faltan. La base de la API debe ser https; solo se admite http en `localhost`, `127.0.0.1` o `10.0.2.2` (el alias del emulador).

`docs/entra-id.md` describe el registro del cliente, la URI de vuelta y el permiso delegado. Los identificadores reales no se versionan.

## Compilar

```bash
dotnet restore src/Comicteca.App/Comicteca.App.csproj
dotnet build src/Comicteca.App/Comicteca.App.csproj -c Release -f net10.0-android
```

Para compilar sin los valores locales, el CI pasa un client ID de ceros:

```bash
dotnet build src/Comicteca.App/Comicteca.App.csproj -c Release -f net10.0-android \
  -p:AndroidClientId=00000000-0000-0000-0000-000000000000
```

El 28 de noviembre de 2026 se instaló el SDK de Android en `$HOME/Android` (herramientas de línea de comandos, `platform-tools`, `emulator` y la imagen de API 35) y el emulador arrancó. En esa fecha la compilación local de C# y XAML con `dotnet build -f net10.0-android` no se había repetido en este equipo después de instalar el SDK: el build verificable era el del workflow de Android, que trae el SDK y el JDK y compila en cada PR. El APK firmado de la release se instaló y abrió en el emulador con `adb install -r`. El 22 de diciembre de 2026 sí se repitió el build local (ver el párrafo siguiente).

El 22 de diciembre de 2026, la comprobación local de `dotnet build src/Comicteca.App/Comicteca.App.csproj -c Release` sin configurar `AndroidSdkDirectory` y con el JDK 25 del `PATH` falló con `XA5300`: no encontró el directorio del Android SDK y el JDK no contiene `jar`. Después se instalaron en el equipo el JDK 21 local (Temurin, sin root) y los paquetes de SDK `build-tools;36.0.0` y `platforms;android-36`; con ellos el build local de `net10.0-android` terminó con 0 errores, también con configuración local falsa para probar la interfaz en el emulador. La compilación del workflow de Android quedó validada en el CI de la PR #98 el 22 de diciembre de 2026. El detalle de la prueba está en «Probar en el emulador».

## Firmar y publicar

El binario **no se distribuye desde el repositorio público ni desde los artefactos del run**. En una pull request el workflow compila con una clave efímera, comprueba que el APK existe y lo borra. En un push a `main` lo firma con la clave del propietario (`ANDROID_KEYSTORE_BASE64`) y lo publica en la release del canal privado, que se lee del secreto `APK_DIST_REPO`; el token de publicación es `APK_DIST_TOKEN`. Ese canal no se nombra ni se enlaza desde aquí.

1. Crea el keystore fuera del repositorio, una sola vez:

   ```bash
   mkdir -p "$HOME/claves/comicteca"
   keytool -genkeypair -v \
     -keystore "$HOME/claves/comicteca/android.jks" \
     -alias comicteca \
     -keyalg RSA -keysize 4096 -validity 10000
   ```

2. Guarda las contraseñas en el gestor de secretos y expórtalas solo en la sesión de compilación. No las escribas en el repositorio, en un script versionado ni en el historial del shell:

   ```bash
   export AndroidSigningStorePass="<contraseña-del-keystore>"
   export AndroidSigningKeyPass="<contraseña-de-la-clave>"
   ```

3. Publica el APK firmado:

   ```bash
   dotnet publish src/Comicteca.App/Comicteca.App.csproj \
     -c Release -f net10.0-android \
     -p:AndroidKeyStore=true \
     -p:AndroidSigningKeyStore="$HOME/claves/comicteca/android.jks" \
     -p:AndroidSigningKeyAlias=comicteca
   ```

   El archivo queda en `src/Comicteca.App/bin/Release/net10.0-android/publish/com.lanuzalorenzo.comicteca-Signed.apk`. El keystore y las contraseñas viven fuera de Git y del CI público.

4. El APK no va al repositorio público ni a los artefactos del run: el workflow lo publica en la release privada. Si lo generas en local, llévalo a ese mismo canal; los secretos `APK_DIST_TOKEN` y `APK_DIST_REPO` guardan el destino y la credencial.

## Instalar

Con el móvil conectado y la depuración USB activa:

```bash
adb install -r src/Comicteca.App/bin/Release/net10.0-android/publish/com.lanuzalorenzo.comicteca-Signed.apk
```

También se puede copiar el APK al móvil, abrirlo desde el explorador de archivos y permitir la instalación de esa fuente. Si cambia la clave de firma, Android rechaza la actualización: desinstala la versión anterior antes de instalar.

La primera vez, el cliente abre el navegador del sistema para entrar con Entra ID. Si el móvil no vuelve a la aplicación, revisa que la URI `msal<client-id>://auth` esté registrada y que el APK se compiló con el mismo client ID en `Android.props`.

## Probar en el emulador (Ubuntu)

El emulador sirve para comprobar la instalación, el arranque, el listado, el detalle y los estados de error sin depender de un móvil. No sustituye la prueba en el móvil real.

**Sesión del 2026-11-28:** ejecutado. El SDK se instaló en `$HOME/Android` con `cmdline-tools`, `platform-tools`, `emulator` y la imagen `system-images;android-35;google_apis;x86_64`. El AVD `comicteca` (Pixel 6, Android 15) arrancó con KVM en unos 20 s, el APK firmado de la release privada se instaló con `adb install -r` y la app abrió en la pantalla de acceso. `adb shell dumpsys window` muestra `FLAG_SECURE` en la ventana de Comicteca, así que una captura sale en negro por diseño; el contenido se comprobó con `uiautomator dump`. Falta entrar con la cuenta real, que necesita las credenciales del propietario.

**Sesión del 2026-12-22:** ejecutado el build local y la prueba en `emulator-5554` con el APK compilado en el equipo, instalado con `adb install -r`. Se probaron dos builds:

- **Sin configuración local** (client ID de ceros): la app muestra la pantalla «Falta configurar la sesión» con `Autenticacion:Authority`, `Autenticacion:ClientId` y `Api:BaseUrl`. Es el APK final que queda instalado.
- **Con configuración local falsa** (`ClientId 11111111-1111-1111-1111-111111111111`, `Authority https://login.example.invalid/tenant/v2.0`, `Api:BaseUrl http://10.0.2.2:18080`): la app muestra la cabecera «Comicteca», el botón «Iniciar sesión», el mensaje «Inicia sesión para ver la colección…» y el pie «© 2026 Lorenzo Lanuza · Aplicación personal». Al pulsar «Iniciar sesión» con la Authority falsa aparece el error controlado «No se pudo iniciar sesión: AADSTS50049: Unknown or invalid instance…», sin cierre inesperado. Con una API falsa en el puerto 18080 se observaron `GET /health 200` y `GET /health 503`; el aviso de conexión no se veía porque `AvisoConexion` no estaba enlazado en `InicioPage.xaml`, y se corrigió y enlazó el mismo día (lo cubre la prueba e2e).

Para la prueba con `http://10.0.2.2:18080` se permitió temporalmente tráfico en claro solo para `10.0.2.2` en `network_security_config.xml`; después se restauró el archivo y se borraron `appsettings.Local.json` y `Android.props`, y se rehízo e instaló el build final sin configuración local. El repositorio mantiene `cleartextTrafficPermitted="false"` para todas las configuraciones. `FLAG_SECURE` vuelve a dejar las capturas en negro; la interfaz se leyó con `uiautomator dump`.

### Requisito: KVM

La imagen `x86_64` necesita virtualización por hardware. Comprueba que el dispositivo existe y que tu usuario puede abrirlo:

```bash
ls -l /dev/kvm
id -nG | tr ' ' '\n' | grep -x kvm
```

Si `/dev/kvm` no existe, habilita la virtualización en la BIOS y carga el módulo (`kvm_intel` o `kvm_amd`). Si existe pero el usuario no está en el grupo `kvm`, añádelo y vuelve a iniciar sesión:

```bash
sudo usermod -aG kvm "$USER"
```

Sin KVM, el emulador x86_64 no arranca con aceleración o lo hace con un rendimiento que no sirve para probar la interfaz.

### Paquetes de Android

Con el SDK de Android instalado y `sdkmanager` en el `PATH` (el mismo `AndroidSdkDirectory` de §Requisitos):

```bash
sdkmanager --licenses
sdkmanager "platform-tools" "emulator" "system-images;android-35;google_apis;x86_64"
```

`platform-tools` aporta `adb` y el paquete `emulator` aporta el binario `emulator`. `avdmanager` viene con las herramientas de línea de comandos (`cmdline-tools`), igual que `sdkmanager`. La imagen es API 35 con servicios de Google, la que trae navegador para el inicio de sesión.

### Crear el AVD y arrancarlo

```bash
avdmanager create avd -n comicteca \
  -k "system-images;android-35;google_apis;x86_64" \
  -d pixel_6
emulator -avd comicteca
```

Si el teclado físico no llega a la aplicación, comprueba que el AVD tiene `hw.keyboard = yes` en `~/.android/avd/comicteca.avd/config.ini`. Con teclado físico, Android puede ocultar el de pantalla; se deja disponible con:

```bash
adb shell settings put secure show_ime_with_hard_keyboard 1
```

En otra terminal, espera a que termine el arranque:

```bash
adb wait-for-device shell getprop sys.boot_completed
```

La respuesta `1` indica que el sistema está listo.

### Instalar el APK

El APK sale del canal privado del propietario o de una compilación local con los pasos de §Firmar y publicar. Una vez descargado o generado:

```bash
adb install -r <ruta-al-apk>
```

El APK compilado en local queda en `src/Comicteca.App/bin/Release/net10.0-android/publish/com.lanuzalorenzo.comicteca-Signed.apk`.

### API local y sesión

Desde el emulador, `10.0.2.2` es el equipo anfitrión. La validación de configuración admite `http://10.0.2.2:5094` como base de la API, pero el manifiesto fija `android:usesCleartextTraffic="false"` y `networkSecurityConfig` bloquea el tráfico en claro también en Debug: la dirección pasa la validación y el sistema corta la conexión. Hoy no hay excepción de depuración en el repositorio. Para probar contra la API local hace falta HTTPS con un certificado que el emulador acepte, lo que exige un almacén de confianza del sistema, o una excepción temporal de laboratorio como la usada el 2026-12-22 solo para `10.0.2.2`, que debe restaurarse antes de cerrar; la vía directa es la API desplegada, que ya es HTTPS.

El inicio de sesión abre el navegador del sistema. La imagen `google_apis` trae uno; la imagen `default` (AOSP) puede no traerlo y entonces el flujo de MSAL no se puede completar. La URI de vuelta sigue siendo `msal<client-id>://auth`, con el client ID de `Android.props` y el registro de `docs/entra-id.md`.

### Prueba e2e automática

`tests/e2e/android/` recorre la app en el emulador sin tocar Entra ID ni secretos:

- `start.sh` levanta el emisor OIDC de prueba y la API en `Production` sobre HTTPS (`127.0.0.1:5194` y `127.0.0.1:5195` por defecto, con `COMICTECA_ANDROID_API_PORT` y `COMICTECA_ANDROID_IDP_PORT`), con una CA efímera separada del certificado del servidor y una base SQLite temporal.
- `confiar-ca.sh` instala la CA efímera en el almacén de sistema del emulador Android 15 (APEX de Conscrypt, bind mount y reinicio del framework). Es solo del emulador de prueba: el APK mantiene `networkSecurityConfig` y `cleartextTrafficPermitted="false"`.
- `run.sh` compila la API, arranca la pila, genera `appsettings.Local.json` de prueba con `ValidarAuthority=false` (solo se admite para autoridad loopback), compila el APK, instala CA y APK, conecta los puertos con `adb reverse` y ejecuta la prueba; al salir restaura la configuración y para la pila.
- `prueba-android.js` usa solo Node, `adb` y `uiautomator`, sin dependencias npm. Como la actividad mantiene `FLAG_SECURE`, lee el árbol de accesibilidad en vez de capturas. Recorre el humo sin sesión, el login con el emisor de prueba (Chrome del emulador acepta la CA solo en la prueba), «Mi colección» con paginación y búsqueda por código, estados «Tengo» y «Leído» independientes, detalle de obra, Catálogo sin «Lo tengo» ni alta libre, filtros y fuentes plegables, Privacidad, diagnóstico, cuarentena y el cierre de sesión. Se ejecutó en verde el 27 de diciembre de 2026 en el emulador API 35 con 84 comprobaciones sobre el APK compilado e instalado.

Invocación local, con el AVD `comicteca` arrancado y `adb root` disponible:

```bash
RUNNER_TEMP=/tmp/opencode \
ADB="$HOME/Android/platform-tools/adb" \
AndroidSdkDirectory="$HOME/Android" \
JavaSdkDirectory="$HOME/.local/opt/jdk-21-download/jdk-21.0.13.1+2" \
bash tests/e2e/android/run.sh
```

Validado en local el 22 de diciembre de 2026 desde un emulador recién reiniciado: 54 comprobaciones en verde con el modelo anterior de series y tomos. El 27 de diciembre de 2026 la prueba reescrita para «Mi colección», detalle de obra, Catálogo, Privacidad, menú superpuesto y filtros y fuentes plegables pasó **84 comprobaciones en verde** en el emulador API 35 sobre el APK compilado, con puertos y procesos limpios al terminar. El workflow aparte `.github/workflows/android-e2e.yml` (manual con `workflow_dispatch` y nocturno, sin ser check de PR) define el job `e2e` (emulador API 35, KVM, `ReactiveCircus/android-emulator-runner` fijado a `v2.38.0`, `-writable-system`), que ejecuta `tests/e2e/android/run.sh` y sube los registros y el XML de pantalla si falla; **pendiente de su primera ejecución en GitHub** al escribir esto.

La prueba destapó y se corrigieron en la app: la cancelación de una petición ya no cuenta como fallo del cortocircuito; el listado sincroniza `SeriesVisibles` en sitio para que el buscador no pierda el foco; el vacío y el aviso de conexión viven en el encabezado en todos los estados; el detalle notifica `PuedeOperar` al terminar la carga; y MSAL solo desactiva la validación de autoridad con `Autenticacion:ValidarAuthority=false` en loopback.

Límites: no cubre el login real con Entra ID (MFA y consentimiento), ni la prueba en móvil físico, ni el APK de distribución; el emulador usa una imagen `google_apis` userdebug para `adb root`.

### Límites del emulador

- El emulador no acredita el comportamiento en un móvil real: el rendimiento, la pantalla táctil, el conmutador de aplicaciones con `FLAG_SECURE` y el retorno desde el navegador se comprueban en el dispositivo.
- El emulador tampoco acredita la cámara, el diálogo real de permiso `CAMERA`, la denegación permanente con vuelta a ajustes, la lectura de un cómic con luz real ni el comportamiento del lector en un APK con AOT/trimming; esas comprobaciones quedan para un móvil físico.
- El emulador no valida la firma de distribución ni el canal privado; eso se prueba instalando el APK firmado en el móvil.
- La prueba con la cuenta real sigue pendiente: el emulador no la sustituye.

## Seguridad

- Cliente público con PKCE y sin secreto. El token se guarda en SecureStorage y el cierre de sesión borra la caché de MSAL y las claves `comicteca.token`, `comicteca.cuenta` y `comicteca.expira`. El estado de sesión es uno solo para todas las pantallas —una instancia en el contenedor de dependencias—, así que cerrar en cualquiera cierra en todas y ninguna pantalla oculta recarga ni navega por su cuenta.
- La ventana lleva `FLAG_SECURE`: el sistema la excluye de capturas y de la vista previa del conmutador de aplicaciones.
- `android:allowBackup="false"`, `fullBackupContent="false"` y reglas de extracción que excluyen la copia y la transferencia.
- `android:usesCleartextTraffic="false"` y `networkSecurityConfig` con `cleartextTrafficPermitted="false"` para todas las configuraciones, también Debug.
- Solo los permisos `INTERNET` y `CAMERA`, con `android.hardware.camera required=false` para que la app se instale en dispositivos sin cámara. `CAMERA` se solicita en tiempo de ejecución solo al pulsar «Escanear»; no se piden almacenamiento, ubicación ni cámara en segundo plano. El lector no envía ni guarda vídeo o fotogramas: lee en el dispositivo y los descarta al leer, cancelar o salir.
- `FLAG_SECURE` en la actividad principal: sin capturas ni vistas previas en el conmutador de aplicaciones.
- Release sin `debuggable`, con trimming parcial, R8 y AOT.
- El registro escribe método, ruta, estado, duración y tipo de error. Nunca escribe `Authorization`, el cuerpo de la petición, el cuerpo de la respuesta, el token, el `oid` ni datos de la colección. Hay una prueba que lo comprueba.
- La pantalla de diagnóstico no muestra el token: solo su caducidad.

## Observabilidad

- Serilog escribe un archivo JSON rotativo en `FileSystem.AppDataDirectory/registro`, con siete días de retención y 5 MB por archivo.
- `ActivitySource` `Comicteca.App.Api` y `Meter` `Comicteca.App` registran peticiones, fallos y latencia.
- Si `Telemetria:OtlpEndpoint` está vacío no se crea ningún exportador. Si tiene una dirección, se exportan trazas y métricas por OTLP a ese endpoint.
- La pantalla de diagnóstico enseña versión, base de la API, último estado y latencia, caducidad del token, conectividad y hora de la comprobación, y copia ese texto sin secretos.

## Pruebas

```bash
dotnet test tests/Comicteca.App.Tests/Comicteca.App.Tests.csproj -c Release \
  /p:CollectCoverage=true \
  /p:CoverletOutput="$PWD/cobertura/" \
  /p:CoverletOutputFormat=cobertura \
  /p:Include="[Comicteca.App.Core]*" \
  /p:Threshold=70 /p:ThresholdType=line /p:ThresholdStat=total
```

Cubre las **245 pruebas** del núcleo Android y de las piezas compartidas que consume, en verde el 27 de diciembre de 2026: validación y formato, DTOs del contrato —incluidos `FichaConEstadoDto`, `GrupoMiColeccionDto`, `ObraMiColeccionDto` y `EstadoCuentaDto`—, «Mi colección» paginada y filtrada en servidor —incluido el cambio de página que mantiene la actual y muestra `Actualizando` hasta la respuesta y el filtro que conserva la instancia de las obras que siguen—, ViewModels de «Mi colección», detalle de obra, cuarentena y Catálogo (entrar, salir, cargar, vacío, error, reintento, estados «Tengo» y «Leído» independientes, quitar «Tengo» conserva «Leído», desmarcar los dos borra la asociación, 404 y sesión caducada; el detalle de obra notifica `PuedeOperar` al terminar la carga; la cuarentena es de solo lectura y sin sesión no llama a la API), fuentes, ejecuciones, conflictos, resolución, mapeos y procedencia en `BibliotecaViewModel` y `ClienteApi`, búsqueda por código, sesión, almacén, redacción del registro, configuración ausente y `ValidarAuthority` solo desactivable en loopback, el cliente HTTP contra un servidor falso —200, 401, 403, 409, 429, 500, timeout, cancelación y fallo de red, incluidos `GET /api/mi-coleccion`, `GET /api/mi-coleccion/{obraId}`, `PUT /api/cuenta/fichas/{id}/estado`, `GET /api/catalogo/por-codigo/{codigo}`, `GET /api/cuarentena` y las rutas de fuentes y procedencia— y la resiliencia: un `POST` no se reintenta ante un fallo de red, un `GET` con 5xx se intenta tres veces y diez cancelaciones y diez 404 no abren el cortocircuito.

El lote del 25 de diciembre añadió pruebas del contrato compartido y del núcleo Android para la pantalla de Biblioteca —consulta, ficha, alta, edición, baja e importación válida e inválida con 400 estructurado por campo, fila y motivo—, la búsqueda por código y el lector tras interfaz con un escáner falso, incluidos cancelación, error, permiso denegado, caída a entrada manual y que escanear solo busca y confirma sin crear. El lote del 26 de diciembre retiró «Lo tengo» y el alta libre del Catálogo, añadió `ObraViewModelTests` y los casos de estados de cuenta y «Mi colección», y amplió el núcleo con fuentes, ejecuciones, conflictos, resolución, mapeos y procedencia; la suite quedó en **245 pruebas en verde** el 27 de diciembre de 2026. El umbral de cobertura del workflow sigue en 70 % de línea sobre `Comicteca.App.Core`, excluido el código generado de los eventos de registro; la última medición anotada antes de este lote fue 85,43 % el 25 de diciembre de 2026 y no se ha repetido con cobertura el 26. La UI nueva de fuentes en XAML se compiló y se recorrió en el emulador API 35 el 27 de diciembre de 2026 dentro de la e2e de 84 comprobaciones.

## Límites

- No se ha probado en un móvil real: ni el login, ni la instalación, ni «Mi colección» paginada, ni el detalle de obra con sus estados, ni la cuarentena, ni el Catálogo, ni la búsqueda por código, ni el lector con cámara, ni el flujo con la cuenta del propietario.
- El 22 de diciembre de 2026 el cliente compiló en local con SDK de Android y JDK 21 y la e2e recorrió en el emulador la app completa contra el emisor OIDC de prueba, incluida la pantalla de cuarentena con sesión; el fallo `XA5300` de la primera comprobación quedó resuelto al configurar el SDK y el JDK con `jar`, y `AvisoConexion` ya está enlazado en `InicioPage.xaml`. El lote del 25 de diciembre dejó 219 pruebas en verde y el APK Release con AOT/trimming compiló en local sin errores ni avisos ese día. El lote del 27 de diciembre dejó **245 pruebas del núcleo en verde** en local, compiló el APK del modelo nuevo y el rediseño con el SDK de Android y el JDK 21, y ejecutó la e2e Android en el emulador API 35 con 84 comprobaciones en verde sobre ese APK; la pasada histórica del 22 de diciembre tenía 54 comprobaciones del modelo anterior.
- La cámara, el permiso `CAMERA`, la lectura local en cómics con ZXing.Net.Maui, la caída a entrada manual y el comportamiento en ejecución del APK con AOT/trimming no se han probado en un móvil físico; las pruebas del núcleo usan un escáner falso y la e2e puede simular permiso o denegación, pero no sustituyen esa comprobación. La compilación Release con AOT/trimming se comprobó en local el 25 de diciembre de 2026 con el modelo anterior.
- Las migraciones de Biblioteca, Cuarentena, `AsociacionesCuenta` y `ProcedenciaExternas` y la recuperación de la colección real se verificaron en Azure SQL el 27 de diciembre de 2026 con una restauración previa comprobada; la conciliación de la colección real sigue pendiente. El mantenimiento del Catálogo, la importación, los estados de cuenta y la migración de backfill se han probado en local con SQLite y datos de demostración.
- El emulador arrancó y la app se instaló y abrió en la pantalla de acceso el 2026-11-28 (Android 15, API 35); falta entrar con la cuenta real y la prueba en un móvil físico. El job `e2e` del workflow aparte `.github/workflows/android-e2e.yml` está añadido pero pendiente de su primera ejecución en GitHub.
- No se ha instalado un APK firmado con la clave de distribución en un móvil real; en el emulador sí se instaló el APK firmado de la release.
- No tiene límite de error global equivalente al `ErrorBoundary` de la web: `PantallaSinConfiguracionPage` cubre claves ausentes y configuración inválida al arrancar, pero un fallo de render no tiene pantalla propia.
- La pantalla no se ha revisado con lector de pantalla ni en un dispositivo de gama baja.
- En una PR el CI compila con una clave efímera y descarta el APK; en `main` lo firma con la clave del propietario y lo publica en la release privada. Lo que se publica en el run es la cobertura y el SBOM, no el binario.
