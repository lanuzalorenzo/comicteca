# Cliente Android

El cliente Android es un corte vertical en **Parcial**: compila en Release con .NET MAUI, el núcleo tiene pruebas en verde y la e2e está adaptada a la autenticación local por clave. Se validó en el emulador API 35 antes de la migración local; la e2e reescrita para HTTP local y clave local queda pendiente de repetir en el emulador. Faltan la prueba en un móvil físico y la cámara real.

## Alcance

- **Acceso local.** La API usa una sola clave (`Autenticacion:TokenLocal`) y la cuenta fija `propietario`. La app pide la clave en una cabecera inline al pulsar «Iniciar sesión» (etiqueta `Clave de acceso local`, botones «Cancelar» y «Entrar»), la guarda en `SecureStorage` y la envía como `Authorization: Bearer`. No hay Entra ID, MSAL, navegador del sistema ni proveedor externo. La clave no se valida hasta la primera llamada a la API; si la API la rechaza (401), la app borra la sesión y vuelve a pedirla. Al cerrar sesión se borra la clave y se limpian claves de sesiones anteriores. La cabecera muestra `propietario` cuando hay sesión.
- **«Mi colección»** es la portada: lista por obra y editorial los grupos derivados del Catálogo y los estados de la cuenta, de 24 en 24, con recuento global de «Tengo» y «Leído», filtros de editorial y texto en servidor y un botón para abrir el detalle de la obra. No existe alta libre de series ni tomos.
- **Búsqueda y escáner.** La portada muestra visibles de entrada la búsqueda por EAN/ISBN y el botón «Escanear». Si la ficha no está en el Catálogo lo explica y ofrece abrir el Catálogo con ese código. La ficha encontrada muestra sus estados «Tengo» y «Leído» como botones independientes y un enlace para abrir la obra.
- **Detalle de obra (`ObraPage`).** Carga `GET /api/mi-coleccion/{obraId}?editorial=` y muestra todas las fichas de esa obra y editorial con sus estados «Tengo» y «Leído» independientes; cambiar uno no elimina el otro, se permite «Leído» sin «Tengo», y desmarcar los dos elimina la asociación sin tocar el Catálogo. Vuelve a «Mi colección».
- **Catálogo (`BibliotecaPage`).** Pantalla de administración separada de la colección: lista y busca fichas de 24 en 24, abre la ficha y permite crear, editar, borrar con confirmación e importar un CSV pegado como texto (sin selector de archivo), con errores por fila, campo y motivo y la misma cabecera `Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan` que la web y la API. No muestra «Lo tengo» ni añade fichas a la colección.
- **Búsqueda por código.** Normaliza y valida EAN/ISBN con la misma lógica que la web y la API; el catálogo responde con la ficha y sus estados actuales.
- **Lector local.** Pide el permiso `CAMERA` solo al pulsar «Escanear», lee en el dispositivo con `ZXing.Net.Maui.Controls` 0.10.4 (MIT) y alimenta la búsqueda; no envía vídeo ni fotogramas a la API ni a terceros, no guarda imágenes y, si el permiso se deniega, no hay cámara o la lectura falla, muestra el motivo y permite teclear el código. La vista de cámara y el permiso viven en `Comicteca.App`; el flujo probado con escáner falso vive en `Comicteca.App.Core`. Escanear solo busca y confirma: nunca crea un tomo ni una ficha.
- **Cuarentena (`CuarentenaPage`).** Lista las filas «sin conciliar» en solo lectura con carga, error con reintento, sesión, lista vacía, marca, detalle y código, sin acciones de editar, borrar, crear ni enlazar.
- **Privacidad y diagnóstico.** El aviso de privacidad explica qué datos guarda la app y enlaza desde la entrada. El diagnóstico muestra estado, latencia, conectividad (`La API responde`), sesión (`Clave local guardada` o `Sin sesión`) y hora de comprobación; no muestra la clave ni tokens.
- **Cabecera y menú.** Cabecera con menú superpuesto y cierre de sesión; tema oscuro y capa de identidad 2.3.0.

## Proyectos

| Proyecto | Qué contiene | Se prueba |
|---|---|---|
| `src/Comicteca.Client` | Contrato compartido con la web: DTOs, rutas y validación/normalización de códigos | `tests/Comicteca.Client.Tests` (incluido en `Comicteca.slnx`) |
| `src/Comicteca.App.Core` | ViewModels, servicios, sesión local y flujo de escáner tras interfaz `IEscannerDeCodigo` | `tests/Comicteca.App.Tests` (fuera de `Comicteca.slnx`) |
| `src/Comicteca.App` | App .NET MAUI: páginas XAML, plataforma Android, `SecureStorage`, cámara y configuración local | Compilación Android en `android.yml`; e2e en `android-e2e.yml` |
| `tests/e2e/android` | Arranque de API local con base temporal, compilación e instalación del APK, `adb reverse` y `prueba-android.js` | `run.sh` en emulador API 35 |

## Configuración local

1. Copia `src/Comicteca.App/appsettings.Local.example.json` a `src/Comicteca.App/appsettings.Local.json` (ignorado por Git).
2. Indica la URL de la web local en `Api:BaseUrl`, por ejemplo `http://<ip-del-equipo-en-la-red-de-casa>:5077`. La web nginx reenvía `/api/` a la API, así que la app habla con el mismo origen que el navegador. Para pruebas con `adb reverse` se usa `http://127.0.0.1:5194`.
3. Deja `Telemetria:OtlpEndpoint` vacío si no hay colector local.

La app permite tráfico en claro solo para la red de casa (`usesCleartextTraffic="true"` y `network_security_config.xml`), con copia de seguridad desactivada. La clave se escribe en `SecureStorage`; el archivo de configuración se incrusta al compilar, así que después de cambiarlo hay que recompilar.

## Compilar

```bash
dotnet publish src/Comicteca.App/Comicteca.App.csproj -c Release -f net10.0-android
```

En el CI, `.github/workflows/android.yml` instala `maui-android`, compila el APK Release con una clave efímera y lo descarta: el binario no se publica como artefacto. El run sube la cobertura del núcleo y el SBOM CycloneDX del cliente, no el APK.

Para una instalación propia en un móvil real, firma el APK con un keystore local fuera de Git (`Android.props` y el keystore están ignorados) y no copies el binario ni el keystore al repositorio.

## Probar en el emulador (Ubuntu)

Requisitos: Android SDK (platform-tools y platform 35), JDK 21, `adb` y un emulador Android 15 (API 35) `google_apis` arrancado. Ver [`pruebas.md`](pruebas.md) para el detalle de variables (`AndroidSdkDirectory`/`JavaSdkDirectory` o `ANDROID_HOME`/`JAVA_HOME`).

```bash
bash tests/e2e/android/run.sh
```

El orquestador compila la API, arranca `tests/e2e/android/start.sh` con una base SQLite temporal y la clave `clave-android-e2e`, escribe temporalmente `appsettings.Local.json` con `Api:BaseUrl=http://127.0.0.1:<puerto>`, compila e instala el APK, ejecuta `adb reverse tcp:<puerto> tcp:<puerto>`, corre `prueba-android.js` y restaura la configuración al terminar. No necesita Chrome, CA propios ni proveedores externos.

## Pruebas

- `Comicteca.App.Tests`: 217 pruebas del núcleo en verde el 28 de diciembre de 2026 en local, incluidas sesión local y SecureStorage con almacén simulado, «Mi colección», detalle, Catálogo, importación, búsqueda por código, cuarentena, privacidad, diagnóstico y lector con escáner falso (cancelación, error, permiso denegado y caída a entrada manual). El umbral de cobertura de línea sobre `Comicteca.App.Core` es 70 % en CI; la última medición anotada antes de este lote fue 85,43 % el 25 de diciembre de 2026 y no se ha repetido tras la migración.
- `Comicteca.Client.Tests`: 69 pruebas del contrato compartido en verde el 28 de diciembre de 2026.
- `prueba-android.js` recorre la app en el emulador: acceso inline con la clave local, `propietario`, «Mi colección» paginada y filtrada, detalle y estados, Catálogo, cuarentena, privacidad, diagnóstico y cierre de sesión. Está adaptada a la clave local y pendiente de repetir en el emulador tras la migración. Espera con timeouts a `adb`, mantiene la pantalla encendida en el emulador y, si falla, guarda el resumen y el árbol de accesibilidad completo, `dumpsys` de actividad, ventana, dispositivo y paquete, y logcat filtrado, con la clave redactada; el workflow los sube como artefactos.

## Seguridad

- La clave local se guarda en `SecureStorage` y nunca se escribe en logs, diagnóstico ni archivos de datos. El tráfico es HTTP en la red de casa: la clave protege el acceso a la API, no cifra el transporte. No usar la app fuera de la red doméstica.
- `android:allowBackup="false"`, `fullBackupContent="false"` y reglas de extracción para que la clave no salga en copias del dispositivo. El tráfico en claro se permite solo por la configuración de red local.
- El permiso `CAMERA` se pide en tiempo de ejecución al pulsar «Escanear»; sin permiso la entrada manual sigue disponible. El escáner no envía vídeo ni imágenes.
- La app no habla con servicios de terceros ni con Azure; solo con la URL local configurada.

## Observabilidad

El diagnóstico de la app muestra el estado de la API, la latencia, el resultado de conectividad, la sesión local y la hora de la comprobación. La telemetría OTLP es opcional y se configura en `appsettings.Local.json`; por defecto queda vacía. No hay exportador a Azure Monitor ni a ningún colector en la nube.

## Límites

- No se ha probado en un móvil real: ni la instalación, ni el acceso con la clave local, ni «Mi colección», ni el detalle, ni la cuarentena, ni el Catálogo, ni el lector con cámara real.
- La e2e Android reescrita para la autenticación local y HTTP local está pendiente de su primera ejecución en el emulador API 35; la pasada histórica con la arquitectura anterior no cuenta como evidencia de este flujo.
- La cámara, el permiso `CAMERA`, la lectura con `ZXing.Net.Maui` y la caída a entrada manual no se han probado en un móvil físico; las pruebas del núcleo usan un escáner falso y la e2e puede simular permiso o denegación.
- La compilación Release con AOT/trimming se comprobó en local el 25 de diciembre de 2026 con el modelo anterior; falta repetirla con el cliente actual.
- La conciliación de la colección real y la retirada física de las tablas heredadas `Series` y `Tomos` siguen pendientes. La base local se siembra desde el CSV montado y se verificó con copia/restauración.
- No tiene límite de error global equivalente al `ErrorBoundary` de la web: la pantalla de configuración cubre claves ausentes y configuración inválida al arrancar, pero un fallo de render no tiene pantalla propia.
- La pantalla no se ha revisado con lector de pantalla ni en un dispositivo de gama baja.
