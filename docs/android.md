# Cliente Android

El cliente Android es un corte vertical en **Diseño**: compila y se prueba en el CI, pero no se ha ejecutado en un móvil real ni se ha instalado un APK firmado. Lo que falta está al final.

## Alcance

- Entra y sale con Entra ID mediante MSAL.NET, navegador del sistema y PKCE.
- El listado general muestra solo series con título, editorial y recuento. Cada una abre su detalle con los tomos, el alta de tomo y el borrado de tomo y de serie, con confirmación. No hay tomos ni formularios de tomo anidados en el listado.
- Pagina de 24 en 24 y filtra por editorial y texto; cambiar cualquiera de los dos reinicia la página.
- Cabecera y pie de identidad en todas las pantallas: marca, nombre, sesión y cierre; pie con marca, código, licencia MIT y copyright.
- Mismos estados y mensajes que la web: carga, error con reintento, serie o tomo que ya no existe, vacío, validaciones y confirmaciones.
- Nada de género: el modelo no lo tiene y la exportación tampoco. El filtro es editorial y texto.
- Guarda el token en SecureStorage y lo renueva en silencio.
- Comprueba `/health` al arrancar y enseña un aviso si no hay conexión.
- Tiene una pantalla de diagnóstico sin secretos.

No sustituye a la web: consume la misma API, el mismo registro de Entra ID y el mismo contrato en `Comicteca.Client`.

## Proyectos

| Ruta | Qué contiene |
|---|---|
| `src/Comicteca.Client` | DTOs, rutas, formato, validación, filtro y paginación compartidos con la web |
| `src/Comicteca.App.Core` | Cliente HTTP, sesión, ViewModels de listado y detalle, telemetría y registro. `net10.0`, sin MAUI; se prueba en Linux |
| `src/Comicteca.App` | XAML, MSAL, SecureStorage, manifiesto y arranque. `net10.0-android` |
| `tests/Comicteca.App.Tests` | xUnit, coverlet y un servidor HTTP falso: unitarios y de integración sin emulador |

El proyecto Android no está en `Comicteca.slnx`. Su CI es `.github/workflows/android.yml`; el CI de la web no instala el workload de Android.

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

El 28 de noviembre de 2026 el entorno local no tenía Android SDK. El intento local se detiene antes de compilar C# y XAML:

```text
error XA5300: No se encontró el directorio Android SDK.
error XA5300: Para usar una ruta de acceso de SDK personalizada para una compilación
de línea de comandos, establezca la propiedad "AndroidSdkDirectory".
```

El build verificable es el del workflow de Android: el runner de GitHub trae el SDK y el JDK. El SDK se instala en el runner, no en el entorno local.

## Firmar y publicar

El binario **no se distribuye desde el repositorio público ni desde sus artefactos**. El workflow compila, comprueba que el APK existe y lo borra al terminar. La copia firmada se genera en el equipo del propietario y se publica en su canal privado; ese canal no se nombra ni se enlaza desde aquí.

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

4. Lleva el APK a tu canal privado de distribución. No lo subas a GitHub Releases, a un artefacto del workflow ni a una carpeta del repositorio público.

## Instalar

Con el móvil conectado y la depuración USB activa:

```bash
adb install -r src/Comicteca.App/bin/Release/net10.0-android/publish/com.lanuzalorenzo.comicteca-Signed.apk
```

También se puede copiar el APK al móvil, abrirlo desde el explorador de archivos y permitir la instalación de esa fuente. Si cambia la clave de firma, Android rechaza la actualización: desinstala la versión anterior antes de instalar.

La primera vez, el cliente abre el navegador del sistema para entrar con Entra ID. Si el móvil no vuelve a la aplicación, revisa que la URI `msal<client-id>://auth` esté registrada y que el APK se compiló con el mismo client ID en `Android.props`.

## Seguridad

- Cliente público con PKCE y sin secreto. El token se guarda en SecureStorage y el cierre de sesión borra la caché de MSAL y las claves `comicteca.token`, `comicteca.cuenta` y `comicteca.expira`.
- `android:allowBackup="false"`, `fullBackupContent="false"` y reglas de extracción que excluyen la copia y la transferencia.
- `android:usesCleartextTraffic="false"` y `networkSecurityConfig` con `cleartextTrafficPermitted="false"` para todas las configuraciones, también Debug.
- Solo el permiso `INTERNET`.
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

Cubre 126 pruebas: validación y formato compartidos, DTOs, filtro y paginación, ViewModels de listado y detalle (entrar, salir, cargar, error, reintento, alta de serie y de tomo, bajas con y sin confirmación), sesión, almacén, redacción del registro, configuración ausente y el cliente HTTP contra un servidor falso: 200, 401, 403, 409, 429, 500, timeout, cancelación y fallo de red. La cobertura se queda como artefacto del workflow; el umbral es 70 % de línea en Core y el 28 de noviembre de 2026 se midió 72,5 %.

## Límites

- No se ha probado en un móvil real: ni el login, ni la instalación, ni el listado paginado, ni el detalle con sus acciones, ni el flujo con la cuenta del propietario.
- No se ha instalado un APK firmado con la clave de distribución.
- La pantalla no se ha revisado con lector de pantalla ni en un dispositivo de gama baja.
- El CI compila con una clave efímera y descarta el APK: lo que se publica en el run es la cobertura y el SBOM, no el binario.
