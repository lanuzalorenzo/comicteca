# Guía para agentes: Comicteca

Herramienta personal para llevar la colección de cómics y, más adelante, avisar de las novedades de las series que sigo. Nace como uso propio: no es un producto para terceros y lo que queda en el repositorio es el conjunto inventado de demostración. La instancia desplegada usa la colección real del propietario desde el 2026-11-28; el repositorio no.

## Propósito y alcance

- **Ahora:** cargar la colección desde un CSV, listarla, buscarla, conciliarla contra la Biblioteca y dar de alta o de baja series desde la web o por API; los tomos nuevos solo se vinculan a una ficha de Biblioteca existente.
- **Después:** detectar novedades por serie, huecos en la numeración y avisos periódicos.
- **Fuera:** catálogo colaborativo, mercado de segunda mano, cuentas de terceros, redes sociales.

Cada paso se cierra antes de abrir el siguiente. Un diseño sin ejecutar no es una validación.

## Papel en el conjunto

Es la aplicación principal del portfolio. El banco de pruebas es [`lab-api-local-azure`](https://github.com/lanuzalorenzo/lab-api-local-azure), donde se estrenan los paquetes `LL.*`, los patrones de infraestructura y el diseño asíncrono.

- Nada entra aquí en beta ni sin pasar antes por el CI del banco de pruebas.
- Se presenta como aplicación de uso propio con disciplina de producción, nunca como producto ni como catálogo.
- La infraestructura y la red están **Validado**: desplegadas el 28 de noviembre de 2026, con la web publicada y la API sana; la sesión real quedó probada el 29 de noviembre de 2026, la copia automática de la base se restauró y se comprobó ese día, y el gasto medido del mes fue de 0 € de aplicación más 0,06 € puntuales atribuidos a la verificación de la copia. El aviso de novedades sigue **Diseño**.

## Arquitectura

- `src/Comicteca.Domain`: entidades e invariantes. Sin dependencias. Incluye la etapa 1 de la Biblioteca (`Biblioteca`, `ColeccionBiblioteca`, `ObraBiblioteca`, `FichaBiblioteca`, `CodigoEan` y `FilaEnCuarentena`).
- `src/Comicteca.Application`: DTOs y puertos de lectura y escritura. Solo depende de `Domain`.
- `src/Comicteca.Infrastructure`: EF Core, la carga inicial del CSV y los adaptadores de lectura y escritura, que no dependen del proveedor.
- `src/Comicteca.Infrastructure.SqlServer`: el conjunto de migraciones de Azure SQL. Lo referencian la API y las pruebas.
- `src/Comicteca.Api`: host mínimo con `/health`, `/api/series`, `/api/tomos/por-codigo/{codigo}`, la lectura de la Biblioteca (`/api/biblioteca/fichas` y `/api/biblioteca/fichas/{id}`), la conciliación de la colección (`POST /api/conciliacion`) y la lectura de la cuarentena (`GET /api/cuarentena`).
- `src/Comicteca.Web`: Blazor WebAssembly. Consume la API por HTTP; no referencia capas del servidor.
- `src/Comicteca.Client`: DTOs, rutas, formato, validación y reglas de presentación del listado paginado compartidos con la web y el Android; el alta de tomo solo lleva `FichaBibliotecaId` y `TomoDto` expone los campos de catálogo de solo lectura derivados de la ficha. La normalización EAN/ISBN de lo que se teclea o escanea está en `Validacion.NormalizarCodigo` —quita espacios y guiones, acepta EAN-13, ISBN-10 con `x` minúscula y UPC-A, y valida el dígito de control EAN-13—; la API referencia este proyecto solo para normalizar y validar el código, sin arrastrar dependencias de red: `Microsoft.Extensions.Http.Resilience` va con `PrivateAssets=all` y la web y `App.Core` la declaran en sus proyectos. El filtrado y el corte los hace la API. No depende de la web ni de MAUI.
- `src/Comicteca.App.Core`: cliente HTTP, sesión, ViewModels de listado y detalle, telemetría y registro del cliente Android. `net10.0` sin MAUI; se prueba en Linux.
- `src/Comicteca.App`: cliente Android en .NET MAUI (`net10.0-android`): XAML, MSAL, SecureStorage y plataforma. No está en `Comicteca.slnx`; tiene sus propios workflows: `.github/workflows/android.yml` para el CI de PR y `.github/workflows/android-e2e.yml` para la e2e de emulador, manual y nocturna.
- `tests/Comicteca.App.Tests`: pruebas del núcleo Android con xUnit, coverlet y un servidor HTTP falso. Tampoco está en `Comicteca.slnx`.
- `tests/Comicteca.Tests`: invariantes de dominio y contrato HTTP.
- `tests/Comicteca.Client.Tests`: pruebas del contrato compartido —formato, presentación del listado, validación, errores y reintento de lectura— con umbral del 80 % de línea.

Regla de dependencias: `Domain ← Application ← Infrastructure ← Api`; la arista acotada `Api → Client` existe solo para normalizar y validar el código, sin propagar dependencias de red —`DependenciasDeRedTests` comprueba que el grafo compilado de la API no lleva `Microsoft.Extensions.Http.Resilience` ni `Polly` y que el paquete es privado en `Client`—. No la debilites: la web y el Android consumen el contrato de `Comicteca.Client`; no se duplican DTOs, rutas ni validación entre clientes. La capa `Application` mantiene sus propios DTOs para no depender del cliente; `ContratoDelListadoTests` y `ContratoDelTomoPorCodigoTests` comprueban que lo que serializa el servidor se lee con el contrato del cliente. El proyecto de migraciones de Azure SQL cuelga de `Infrastructure` y no lo conoce ninguna capa salvo la API.

La persistencia es SQLite en local y el despliegue usará Azure SQL (ADR 0003). El esquema se versiona con migraciones de EF Core (Code First): el modelo se escribe en C# y la base se genera desde ahí. No se edita la base a mano. La base (`*.db`) no se versiona. El CSV se copia a la salida del proyecto de API; su ruta se puede cambiar con `Datos:RutaCsv`. La separación de capas, los agregados, los objetos de valor y los puertos se detallan en el [ADR 0016](docs/adr/0016-capas-y-ddd.md).

Con `Pooling=False` (ADR 0003), toda lectura nueva que haga varias consultas EF sobre el mismo contexto debe usar `LecturaEnUnaConexion` y añadir o ampliar una prueba que cuente aperturas y cierres. Las escrituras nuevas que comprueben y guarden deben usar transacción explícita; los métodos actuales de `EfSerieWriter` que aún no la usan quedan como deuda relacionada en la entrada de la bitácora del 25 de diciembre. No se reactiva la agrupación de conexiones sin comprobar antes que Azure SQL sigue auto-pausando.

La búsqueda exacta por código está en `GET /api/tomos/por-codigo/{codigo}`: exige la misma autenticación que el resto de la API, normaliza y valida la entrada con `Comicteca.Client`, responde 400 con el motivo en `errors.codigo` si no es un código válido, 404 si el EAN válido no está en la colección y 200 con el tomo y su serie en DTOs de solo lectura. No consulta servicios externos: busca en `Tomo.Codigo`, que es el EAN-13 canónico de la ficha de Biblioteca. La web y Android todavía no tienen pantalla de búsqueda por código; esta entrega deja el contrato y el endpoint.

La lectura de la Biblioteca está en `IBibliotecaReader` (`Comicteca.Application`) con `EfBibliotecaReader` (`Comicteca.Infrastructure`) y DTOs de solo lectura `FichaBibliotecaDto` y `PaginaDeFichasBibliotecaDto`. `GET /api/biblioteca/fichas/{id}` devuelve la ficha o 404; `GET /api/biblioteca/fichas` busca por `codigo` (normalizado con `Validacion.NormalizarCodigo`, 400 con motivo si no es válido, 404 solo si el EAN válido no existe en la Biblioteca; si existe y otro filtro combinado no deja resultados, responde 200 con página vacía), `titulo`, `coleccion`, `editorial` (contiene, sin distinguir mayúsculas) o `numero` (positivo; 400 con motivo si no lo es o si una cadena supera la longitud del modelo), con la paginación del listado (24 por defecto, máximo 100, página ajustada). `ConsultaDeBiblioteca.Crear` valida que el código sea un EAN-13 normalizado y que el número sea positivo. Exige autenticación, lee sin seguimiento y no expone escritura ni campos editables de la colección. La web y Android todavía no tienen pantalla de consulta de la Biblioteca ni de su mantenimiento; el caso de uso de importación (`IMantenimientoBiblioteca`/`EfMantenimientoBiblioteca`, con `ValidadorImportacionBiblioteca` y `LectorCsvBiblioteca`) está implementado y probado en local, pero no se expone en la API ni en pantallas.

La conciliación de la colección está en `IConciliacionColeccion` (`Comicteca.Application`) con `EfConciliacionColeccion` (`Comicteca.Infrastructure`), `LectorCsvColeccion`, `ValidadorConciliacion` e `ICuarentenaReader`/`EfCuarentenaReader`. `POST /api/conciliacion` acepta un cuerpo vacío, un objeto JSON `{ "csv": "..." }` —la clave `csv` se reconoce sin distinguir mayúsculas, no puede repetirse y cualquier campo extra da 400 en `errors.campos`— o un CSV crudo con `Content-Type: text/csv` o `text/plain`; el CSV tiene cabecera `Serie,Editorial,Numero,Edicion` y una quinta columna opcional `Codigo` (también se aceptan como alias `CodigoEan` e `Isbn`) con el EAN/ISBN, que se normaliza con `Validacion.NormalizarCodigo` y se valida con `CodigoEan`. El límite general de 16 KB por cuerpo se eleva a 1 MB solo en `POST /api/conciliacion` para que quepa el CSV completo. Antes de escribir se validan todas las filas y los errores vuelven como 400 con claves camelCase (`datos`, `csv`, `campos`, `cabecera`, `fila`, `codigo`, `numero`, `serie`, `editorial`, `edicion`); un lote inválido no escribe nada. Cada fila heredada y cada fila del CSV se resuelve primero por EAN/ISBN único y, si no hay coincidencia, por título, editorial y número únicos, sin distinguir mayúsculas ni espacios exteriores. Las confirmadas se enlazan a su ficha —las heredadas en el mismo `Tomo`, limpiando número y edición heredados; las del CSV crean o reutilizan la `Serie` y crean un `Tomo` enlazado—; las no resueltas o ambiguas se conservan en `Cuarentena` —retirándolas de `Tomos` si eran heredadas, sin perder sus datos ni su código EAN/ISBN y eliminando las series que quedan vacías—, deduplicadas por serie, editorial, número, edición y código. Cuando una fila antes no resuelta se resuelve más tarde, su entrada obsoleta se retira de `Cuarentena` sin borrar las filas aún no resueltas. La conciliación no crea ni modifica fichas de Biblioteca, no cuenta la cuarentena como colección ni Biblioteca y es idempotente: repetirla no duplica enlaces ni filas de cuarentena. `FilaEnCuarentena.MarcaSinConciliar` fija el texto `sin conciliar` y `GET /api/cuarentena` devuelve `FilaCuarentenaDto` de solo lectura con esa marca y el campo `Codigo`. La conciliación está validada en local con SQLite temporal y el CSV de demostración; la pantalla de cuarentena de solo lectura existe en web (Validado en local con la e2e del 22 de diciembre de 2026) y Android (Parcial: cliente y ViewModel probados con 142 pruebas del núcleo y la pantalla recorrida con sesión en la e2e del emulador el 22 de diciembre de 2026 contra el emisor de prueba; faltan el login con la cuenta real y la prueba en un móvil físico); faltan la interfaz para lanzar la conciliación y aplicarla sobre la colección real en Azure SQL.

La etapa 1 de la Biblioteca tiene dominio y mapeo EF probados y migración aplicada y verificada en SQLite. El script de SQL Server está generado y comprobado en pruebas, pero todavía no se ha aplicado en Azure SQL. La migración no borra filas: `FichaBibliotecaId` queda nullable en persistencia para conservar filas heredadas en `Tomos` junto con `NumeroHeredado` y `EdicionHeredada` hasta la conciliación de heredados, mientras el dominio y las altas nuevas exigen ficha; `Cuarentena` se crea vacía y su columna `Codigo` nullable conserva el EAN/ISBN de la fila cuando lo trae. La API solo vincula fichas existentes: el alta de tomo acepta únicamente `fichaBibliotecaId` —cualquier otro campo responde 400 en `errors.campos`, la ficha ausente o vacía 400 en `errors.fichaBibliotecaId`, una ficha o serie inexistente 404 y una ficha o un EAN derivado ya vinculados 409— y la conciliación enlaza fichas existentes o mueve lo no resuelto a cuarentena; ninguna crea ni modifica fichas, y la baja del tomo solo quita la posesión sin borrar la ficha. El lector expone en `TomoDto` los campos de catálogo de solo lectura `FichaBibliotecaId`, `Titulo`, `Editorial` y `CodigoEan` derivados de la ficha, con número y edición también derivados; las filas heredadas sin ficha solo muestran su número y edición heredados y su código. La web y Android retiraron el alta libre de tomos y muestran el aviso de que se hará desde la Biblioteca. Faltan la interfaz de alta de tomos desde la Biblioteca en web y Android y la exposición en API y pantallas del mantenimiento de la Biblioteca; el caso de uso de importación (`IMantenimientoBiblioteca`/`EfMantenimientoBiblioteca`) está implementado y probado en local, sin ruta HTTP ni pantalla; la conciliación de heredados está validada en local, su cuarentena ya se consulta en web y en Android, y falta la interfaz para lanzar la conciliación, aplicar las migraciones en Azure SQL y conciliar la colección real.

Las herramientas de EF se restauran con `dotnet tool restore`. Para añadir una migración de SQLite:

```bash
dotnet ef migrations add Nombre --project src/Comicteca.Infrastructure --startup-project src/Comicteca.Api --output-dir Migrations
```

Cada proveedor tiene su propio conjunto de migraciones, porque el modelo cambia de tipos (`TEXT` frente a `nvarchar`). Para Azure SQL:

```bash
dotnet ef migrations add Nombre --project src/Comicteca.Infrastructure.SqlServer --startup-project src/Comicteca.Infrastructure.SqlServer --output-dir Migrations
```

La API elige el proveedor con `Datos:Proveedor` (`Sqlite` por defecto, o `SqlServer` con la cadena `Comicteca`).

## Dos clientes, un contrato

La web y el cliente Android son dos clientes del mismo API. El contrato, el modelo y las reglas de interfaz son uno solo.

- Todo cambio de modelo, endpoint, validación, mensaje o patrón de pantalla se aplica a la web y a la app en el mismo lote; un ítem no se cierra con uno solo. Si uno queda pendiente, el estado lo dice y no se marca Validado.
- El listado general, el detalle por serie, la cabecera y el pie, los estados de carga y error y las confirmaciones se mantienen equivalentes. Las diferencias son solo de plataforma: Razor frente a XAML, MSAL de WebAssembly frente a MSAL nativo.
- La misma exigencia de seguridad, rendimiento, observabilidad y pruebas se aplica a los dos. No hay cliente de segunda: si un control entra en la app —`SecureStorage`, trimming, logs sin PII, métricas, cobertura—, se revisa el equivalente en la web —memoria frente a `sessionStorage`, AOT y compresión, diagnóstico, cobertura— y se anota la diferencia de plataforma.
- Cada ítem de cliente se escribe para los dos; si solo se cumple en uno, queda **Parcial** y lo dice. La web no hereda el estado de la app ni al revés.
- El contrato compartido —DTOs, rutas, formato y validación— vive en `Comicteca.Client`, que referencian la web y `Comicteca.App.Core`; la API referencia solo la normalización y validación del código, sin propagar las dependencias de red del cliente; lo específico de plataforma se queda en su proyecto.
- El reintento de lectura comparte política: la web y Android usan `Microsoft.Extensions.Http.Resilience` y ambos excluyen `POST`. La web encadena `ReintentoDeLectura` tras el portador del token —un reintento fijo de 300 ms para `GET` ante red o 5xx, con 7 pruebas—; Android añade jitter, cortocircuito y tiempo máximo, con dos pruebas propias: un `POST` que falla por red se intenta una vez y un `GET` con 5xx se intenta tres.
- Un control general que falte se resuelve en `shared-dotnet` o en las acciones de `core`, como el resto; no se copia. Los paquetes estándar —MSAL, resiliencia, Serilog, OpenTelemetry— se usan por versión fijada y pasan por el CI.
- La documentación de estados distingue web y Android cuando no estén al mismo nivel.

## Interfaz

- La pantalla principal es un listado de series: título, editorial y recuento. Cada serie abre `/serie/{id}` con sus tomos y sus acciones. Cuando la serie tiene un único tomo sin número, la edición va en la cabecera y el listado de tomos no se muestra; el borrado del tomo queda como acción en la barra. No se anidan tomos, formularios de edición ni borrados por serie; el alta general de serie vive en el listado.
- El listado pagina de 24 en 24 y filtra por editorial y texto en un panel a la izquierda en escritorio, plegable con un botón; en móvil ocupa el ancho y se pliega. Cambiar el filtro reinicia la página.
- Las acciones destructivas viven en el detalle y piden confirmación.
- La cuarentena vive en `/cuarentena`, separada de la colección y de la Biblioteca, y en `CuarentenaPage` de Android, accesible desde el menú de la cuenta o el inicio. Muestra las filas «sin conciliar» en solo lectura, con estados de carga, error con reintento, sesión y lista vacía equivalentes; no tiene acciones de editar, borrar, crear ni enlazar ni cuenta filas como colección ni Biblioteca.
- La cabecera lleva la marca y, a la derecha, la cuenta como menú desplegable (`<details>`) con el cierre de sesión; la sesión ya no va debajo de la cabecera en cada página. Sin navegación hasta que exista. El pie es el de la capa de identidad: marca, «Volver arriba» y copyright; no enlaza al repositorio ni a la licencia y declara que es una aplicación personal.
- El género no está en el modelo ni en la exportación. No se inventa en la interfaz: se decide si entra en la ficha de la Biblioteca con datos propios y entra cuando el modelo lo tenga.

## Documentación

| Documento | Qué contiene |
|---|---|
| `docs/adr/` | Decisiones con alternativas y consecuencias |
| `docs/datos.md` | Origen del CSV, limpieza, cifras y límites |
| `docs/capacidades.md` | Qué se puede afirmar y con qué prueba |
| `docs/costes-observabilidad.md` | Qué se factura en Azure Monitor, escenarios de coste y la decisión de controles |
| `docs/plataforma.md` | Versión de .NET, qué se evaluó y no se usa, y cuándo se revisa |
| `docs/pruebas.md` | Cómo se prueba en local: suite, interfaz, contenedores y checklist |
| `docs/android.md` | Cliente Android: configuración, compilación, firma, instalación y límites |
| `docs/modelo-de-amenaza.md` | Amenazas por endpoint, controles y huecos |
| `docs/entra-id.md` | Registro de las aplicaciones en Entra ID, valores de la sesión y evidencias que hay que guardar |
| `docs/plan.md` | Fases, condiciones de cierre y riesgos |
| `SECURITY.md` | Cómo avisar de una vulnerabilidad y qué entra en el alcance |
| `bitacora/` | Una entrada por hito, con resultado observado |

La bitácora no es un diario: se escribe al cerrar un hito, va ligada a una evidencia y no repite lo que ya dicen los ADR o `capacidades.md`. El motivo de cada cambio vive en el commit.

## Backlog y comando

El backlog no vive aquí: las prioridades, el diario y las reglas transversales se deciden fuera del repositorio y no se publican.

- La documentación versionada —README, `docs/`, bitácora— solo describe lo que cualquiera puede leer.
- Las herramientas locales, como `/retomar`, viven en `.opencode/`, que no se versiona.
- No se añaden rutas locales o del equipo (prefijos de directorio personal o `~`) ni referencias a repositorios privados en archivos nuevos, modificados o commits nuevos; en scripts, documentos y evidencias se usan rutas relativas al clon o variables. El historial completo se revisa antes de abrir o publicar un cambio: las rutas locales y las menciones privadas también cuentan aunque ya se hayan quitado del árbol, y la exposición histórica se documenta sin reescribir para ocultar errores.

## Datos y privacidad

- `data/coleccion.csv` es el conjunto inventado de demostración: serie, editorial, número y edición. La colección real no está en la copia actual ni en el historial alcanzable: se carga con `Datos__RutaCsv` en local y, desde el 2026-11-28, está en la instancia de Azure. Su recuento no se publica.
- No se añaden fechas de compra o lectura, datos de cuenta ni identificadores de terceros.
- La colección real no se publica ni se copia a repos públicos. No está en la copia actual ni en el historial alcanzable: se reescribió el 3 de noviembre de 2026 para retirarla de todos los commits.
- Los datos vienen de una exportación propia; no se redistribuye el catálogo de la fuente.

## Público y privado

El repositorio es público desde el 11 de noviembre de 2026. Todo lo que se escribe se publica tal cual, salvo los datos.

| Pieza | ¿Publicable? | Condición |
|---|---|---|
| Código, pruebas y CI | Sí | Sin credenciales ni rutas personales; el handle de GitHub del feed es público y necesario |
| `README.md`, `docs/`, `bitacora/` | Sí | Sin datos reales ni enlaces a repos privados |
| `data/coleccion.csv` | Sí | Es el conjunto inventado de demostración; la colección real no se versiona y vive en la instancia de Azure |
| `AGENTS.md` | Sí | Es una herramienta del repositorio, no documentación |
| `.opencode/` | No | Herramientas locales, ignoradas por Git |
| `NuGet.config` | Sí | Sin credenciales: lee `%GH_PACKAGES_TOKEN%` del entorno |
| Base local, `appsettings.Local.json`, `src/Comicteca.Web/wwwroot/appsettings.Development.json` | No | Ignorados por Git; el último guarda los valores de Entra ID |
| `src/Comicteca.App/appsettings.Local.json`, `src/Comicteca.App/Android.props`, keystore del Android | No | Ignorados por Git; llevan el client ID local y la firma. El repositorio solo versiona marcadores |

**Aviso importante:** el CSV real estuvo en el historial desde el primer commit. El 3 de noviembre de 2026 se reescribió para sustituirlo por el conjunto inventado en todos los commits. Antes de abrir, el 11 de noviembre de 2026, se comprobó que el CSV del árbol era el inventado, que `forkCount` era 0 en la API de GitHub y que Gitleaks no encontraba nada en 56 commits; el CI `43091975270` repite el escaneo sobre el historial completo con el repositorio ya público. Los clones ajenos y los objetos inalcanzables del remoto no se pueden comprobar desde GitHub: si el CSV reaparece en un clon, ya no se corrige desde aquí.

El procedimiento seguido es la guía pública [Pasar un repositorio de privado a público](https://github.com/lanuzalorenzo/core/blob/main/docs/publicar-un-repositorio.md). Lo propio de este repositorio, ya cumplido, queda como referencia: el CSV y las cifras de `docs/datos.md` son los inventados, y ni la documentación ni la bitácora citan la colección real.

La documentación publicada —README, `docs/` y bitácora— no menciona asistentes ni generación automática: el trabajo se firma como propio. `AGENTS.md` es una herramienta y se publica como tal; `.opencode/`, las herramientas locales, no se versiona.

## Identidad visual

Un solo tema, oscuro. Valores en línea, sin depender de hojas externas:

| Rol | Valor |
|---|---|
| Fondo | `#07131e` |
| Superficie | `#0e2a47` |
| Texto | `#f8fafc` |
| Texto secundario | `#a3b8c9` |
| Acento | `#38bdf8` |
| Acento en hover | `#7dd3fc` |
| Acento profundo | `#0369a1` |

- Un único acento. El color de estado no se usa como superficie ni como adorno.
- La tipografía y la forma siguen la capa de identidad de las webs: Avenir para el texto, cuerpo de 15 px con interlineado 1.8 sobre fondo oscuro, etiquetas de 11 px en caja alta con interletra y titulares con interletra negativa. Tarjetas, formularios, campos y botones van sin radio; el radio queda para etiquetas, píldoras y círculos.
- El pie es el de la capa de identidad, copiada en `src/Comicteca.Web/wwwroot/identidad/` desde la etiqueta `identidad-v1.3.0` y comprobada por huellas (`SHA256SUMS`) en el CI: marca, «Volver arriba» y copyright, sin enlace al repositorio ni a la licencia, y declara que es una aplicación personal. No afirma que los datos sean de demostración: el conjunto inventado es el del repositorio, no el de la instancia.
- Mobile-first: una columna en el móvil; la rejilla crece sola hasta tres columnas en escritorio.
- Un icono propio para la instalación y el lanzador; la pestaña usa la baldosa de la identidad. Ninguna imagen decorativa más. La tipografía es Avenir y la pila del sistema; no se descargan fuentes.
- Todo control tiene un borde de 3:1 como mínimo y foco visible; el objetivo táctil mide 44 px y ningún texto informativo baja de 11 px.

## Verificación

```bash
export GH_PACKAGES_TOKEN="<pat-de-solo-lectura>"
dotnet restore Comicteca.slnx
dotnet build Comicteca.slnx -c Release -warnaserror
dotnet test Comicteca.slnx -c Release --no-build
dotnet format Comicteca.slnx --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

Los mismos pasos corren en `.github/workflows/ci.yml`, que declara `packages: read` para restaurar los paquetes `LL.*`. El CI añade la cobertura del contrato compartido —umbral del 80 % de línea sobre `Comicteca.Client`, sin el contexto generado—, la comprobación de enlaces de la documentación, la publicación de la web vacía y con valores para comprobar con `scripts/comprobar-web-publicada.sh` que lo servido no lleva credenciales ni llaves, la autoprueba del preparador de Static Web Apps y su aplicación sobre la publicación real, el escaneo de secretos con las acciones de `lanuzalorenzo/core`, el análisis estático con CodeQL, la compilación de la IaC con Bicep y su escaneo con Trivy —los escaneos publican SARIF—, el escaneo de las imágenes con Trivy —también con SARIF—, `.github/workflows/codeql-gate.yml` vigila cada mañana y tras cada CI de `main` las alertas abiertas de code scanning y las convierte en un issue, que cierra solo cuando no queda ninguna, y el trabajo «Interfaz en navegador (375 px)» arranca la API y la web y ejecuta `tests/e2e` con Chromium; el procedimiento completo está en `docs/pruebas.md`.

El cliente Android queda fuera de esa solución y se verifica en `.github/workflows/android.yml`: `dotnet test` de `tests/Comicteca.App.Tests` con umbral del 70 % de línea en Core, auditoría de paquetes vulnerables, SBOM CycloneDX y compilación Release del APK con una clave efímera. El APK no se publica como artefacto del run —en un repositorio público lo descargaría cualquiera—: en una pull request se comprueba que existe y se descarta, y en un push a `main` se firma con la clave del propietario y se publica en la release del canal privado, cuyo destino se lee de un secreto y no se versiona. La cobertura y el SBOM sí se publican como artefactos. La prueba e2e en emulador vive en `.github/workflows/android-e2e.yml`, fuera de los checks de PR, y se lanza a mano o cada noche.

Ejecución local: `dotnet run --project src/Comicteca.Api` (puerto 5094) y `dotnet run --project src/Comicteca.Web` (puerto 5077). La autenticación no se apaga en ningún entorno (ADR 0006): sin `Autenticacion__Authority`, `Autenticacion__Audience` y `Autenticacion__CuentaPermitida` la API no arranca, y la web necesita sus valores en un `appsettings` que Git ignora. Los valores de sesión están en `docs/entra-id.md`. La misma pila en contenedores: `export GH_PACKAGES_TOKEN="<pat-de-solo-lectura>"`, exportar `AUTENTICACION_AUTHORITY`, `AUTENTICACION_AUDIENCE` y `AUTENTICACION_CUENTA_PERMITIDA`, y `docker compose up -d --build`, con la base en el volumen `comicteca_datos`. El token viaja al `Dockerfile` como secreto de BuildKit para leer GitHub Packages. La web lee la URL de la API de `wwwroot/appsettings.json`.

## Estados

`Validado · Parcial · Runbook preparado · Diseño · Pendiente`. Hoy: lectura, listado y escritura desde la web y por API **Validado** en local con el conjunto de demostración (20 series, 65 filas, 4 de noviembre de 2026) en la versión anterior; el flujo nuevo de listado general y detalle está **Validado** desde el 28 de noviembre de 2026, con la e2e en verde en el CI ([46196344191](https://github.com/lanuzalorenzo/comicteca/actions/runs/46196344191)) y el recorrido real desde la web publicada el 29; la lectura de una serie por identificador y el rechazo de otro cliente (`azp`) **Validado** en local el 30 de noviembre de 2026, pendiente de fijar `Autenticacion__ClientesPermitidos` (Web + Android) en el despliegue; el diagnóstico de la web está **Validado** en local el 14 de diciembre de 2026 con su prueba de interfaz en la e2e, pendiente de CI; el aviso de privacidad de la web está **Validado** en local el 14 de diciembre de 2026 con su prueba de interfaz en la e2e, pendiente de CI; el listado paginado y filtrado en el servidor **Validado** en local el 21 de diciembre de 2026 (en esa fecha 156 pruebas .NET y 137 del núcleo Android; la suite actual del 25 de diciembre es de 382 pruebas .NET —318 de la API y el dominio y 64 del contrato compartido— y 142 del núcleo Android, además de 116 comprobaciones de interfaz web y 54 de la e2e Android en emulador), con el paginado de la web y Android bloqueado y con «Actualizando» mientras espera la respuesta, desplegado en la revisión `ca-comicteca-dev-eus2-ynl2xg--0000005`, con el CI de `main` en verde (runs 50899827453 y 50899827605) y medido en Azure el 21 de diciembre de 2026 (31,65 s en frío y 2,74–3,81 s por página en caliente, pendiente el desglose de la diferencia con la versión anterior; la regresión en caliente se atribuye como deducción a las conexiones repetidas con `Pooling=False` y se corrigió en local el 25 de diciembre de 2026 con `LecturaEnUnaConexion`, pendiente de desplegar y medir en Azure); la cobertura del contrato compartido **Validado** en local el 21 de diciembre de 2026 (89,93 % de línea con 40 pruebas de entonces, umbral del 80 % en el CI; la última medición es anterior a retirar la validación de tomo sin uso y a añadir la normalización por código; hoy son 64 pruebas del contrato, sin nueva medición de cobertura); la normalización y la búsqueda local por código **Parcial**: contrato, dominio y endpoint validados en local el 22 de diciembre de 2026, pendientes de consumo en web y Android; la lectura de la Biblioteca **Parcial**: puerto, DTOs de solo lectura, búsqueda por EAN/ISBN, título, colección, editorial o número y ficha por identificador validados por contrato en local el 22 de diciembre de 2026, pendientes las pantallas de consulta en web y Android y el mantenimiento; el alta de tomo solo con ficha de Biblioteca existente y la lectura de sus campos de catálogo **Parcial**: dominio, Application y API validados en local el 22 de diciembre de 2026 con SQLite temporal, con rechazo estricto de campos ajenos, 409 para ficha o EAN derivado duplicado y baja que conserva la ficha; pendiente la interfaz de alta desde la Biblioteca en web y Android; la conciliación de la colección con la Biblioteca **Parcial**: caso de uso, lector CSV, cuarentena de solo lectura y endpoints `POST /api/conciliacion` y `GET /api/cuarentena` validados en local el 22 de diciembre de 2026 con SQLite temporal y el CSV de demostración, con resolución por EAN/ISBN o por título, editorial y número, no resueltas en cuarentena con su código y marcadas «sin conciliar», retirada la entrada obsoleta al resolverse una fila, sin altas ni fichas nuevas e idempotencia; la pantalla de cuarentena de solo lectura está **Validado** en web en local el 22 de diciembre de 2026 con la e2e (carga, error con reintento, vacío, sesión, fila con marca y código, ausencia de acciones y recuentos de colección y Biblioteca intactos) y **Parcial** en Android —cliente y ViewModel cubiertos por las 142 pruebas del núcleo y la pantalla recorrida con sesión en la e2e del emulador el 22 de diciembre de 2026 contra el emisor de prueba; faltan el login con la cuenta real y la prueba en un móvil físico—; faltan la interfaz para lanzar la conciliación, aplicar las migraciones en Azure SQL y conciliar la colección real; CORS, cabeceras, límite y salud desde los paquetes compartidos **Validado** en local y CI (run 42237288900, 6 de noviembre de 2026); CSP en la API y en la web **Validado** en local con la pila en contenedores (9 de noviembre de 2026); la CSP de la API pasa a `LL.Security` 0.2.0, con sus pruebas en local; límite de 120 peticiones por minuto y cuerpo máximo de 16 KB —1 MB en `POST /api/conciliacion`— **Validado** en local y contenedor (9 de noviembre de 2026; el límite de conciliación se amplió y probó el 22 de diciembre de 2026); ProblemDetails ante una excepción **Validado** en local y CI (run 42248091775, 6 de noviembre de 2026); el registro de escrituras con la traza W3C de la petición y sin la carga **Validado** en local el 9 de diciembre de 2026 con `LL.Observabilidad` 0.1.1, pendiente el exportador en el despliegue; base con mínimo privilegio **Validado** en el ensayo con SQL Server en contenedor (16 de noviembre de 2026, ADR 0009) y en Azure SQL el 28 de noviembre de 2026 con dos identidades; la copia automática de Azure SQL **Validado** el 29 de noviembre de 2026 con una restauración a un punto en el tiempo y el mismo recuento de series, tomos y auditoría; ensayo en Docker **Parcial**: el 6 de noviembre de 2026 arrancó con el token de `gh` y `read:packages` —API sana, web 200 y 20 series— y el 14 volvió a arrancar con la autenticación obligatoria y valores de prueba —API `healthy`, web 200, 401 sin token y 36 comprobaciones de cabeceras—; el 15 arrancó el perfil de producción de `compose.prod.yaml` con HTTPS y HSTS, 46 comprobaciones de cabeceras sobre TLS y el HTTP redirigido; falta con los valores del tenant, incluido el alta con esa cuenta desde el navegador; el cierre de sesión y el resto del flujo están probados con el emisor de prueba; la web está publicada en Static Web Apps y medida (19 comprobaciones, la última el 29 de noviembre de 2026); la base del despliegue tiene la colección real desde el 2026-11-28, con el recuento fuera de la documentación pública; la prueba de sesión real desde la web publicada quedó hecha el 29 de noviembre de 2026 —alta de serie y de tomo con 201, bajas con 204 y auditoría con la cuenta—; el gasto medido del mes fue de 0 € de aplicación más 0,06 € puntuales atribuidos a la verificación de la copia; novedades **Diseño**. El cliente Android está en **Parcial**: Core y tests pasan en Linux con 142 pruebas, la e2e de 54 comprobaciones quedó en verde en el emulador (Android 15) el 22 de diciembre de 2026 contra el emisor de prueba y el APK firmado se instaló y abrió el 28 de noviembre de 2026; faltan el login con la cuenta real, la prueba en un móvil físico y ver el workflow aparte `android-e2e.yml` en verde en GitHub, y el binario no se distribuye desde el repositorio.
Los ADR de `docs/adr/` usan `**Estado:** Aceptada` como estado de la decisión, no como uno de los cinco estados del artefacto; llevan fecha en la cabecera, que es la del día en que se decidieron.

## Línea base

Los identificadores y el criterio son los de [`shared-dotnet/docs/linea-base.md`](https://github.com/lanuzalorenzo/shared-dotnet/blob/main/docs/linea-base.md). Esta sección traduce a los cinco estados lo que documentan [`docs/capacidades.md`](docs/capacidades.md) y el pipeline; no añade controles fuera de su alcance.

| Id | Estado | Evidencia |
|---|---|---|
| `auth` | Validado | 13 pruebas de contrato en `AutenticacionTests`: 401 sin token en lectura y escritura, 200 con la cuenta permitida con clientes Web y Android, 403 con otra cuenta, sin `azp` o con otro cliente, 401 con otra clave, emisor, audiencia o vigencia, y `/health` anónimo, más 10 de arranque; local con emisor de prueba el 13 de noviembre de 2026 y en CI el 14 ([run 43585948696](https://github.com/lanuzalorenzo/comicteca/actions/runs/43585948696)) para la suite de entonces; el `azp` se añadió el 30 de noviembre de 2026 y la lista Web + Android se validó en local el 25 de diciembre de 2026, pendiente de CI. Contra el tenant real, el 12 de noviembre de 2026: 401 sin token, 403 con otra cuenta y 200 con la permitida. |
| `permisos` | Pendiente | sin `AddPermissionPolicies` ni `RequirePermission`: la API limita a una sola cuenta permitida, no a un permiso por rol. `LL.Security` 0.4.0, que lo trae, está publicado desde el 2026-11-26 ([versión 0.4.0](https://github.com/users/lanuzalorenzo/packages/nuget/LL.Security/1640120491)); falta aplicarlo en la API. |
| `cors` | Validado | `AddDenyByDefaultCors` y `UseCors`; un origen permitido recibe la cabecera y uno desconocido no, en el CI del 2026-11-06 ([run 42237288900](https://github.com/lanuzalorenzo/comicteca/actions/runs/42237288900)). |
| `cabeceras` | Validado | `UseSecurityHeaders` en la API y `docker/cabeceras.conf` en la web; 36 comprobaciones de `tests/e2e/prueba-cabeceras.js` —`nosniff`, `SAMEORIGIN`/`DENY`, `no-referrer`, `Permissions-Policy` y CSP— en local el 13 de noviembre de 2026 y en CI el 14. |
| `csp` | Validado | `ContentSecurityPolicy.DenyAll`; CSP en la API, en la web y en `/_framework/`, con el nonce del importmap comprobado contra la cabecera; local el 13 de noviembre de 2026. La renovación de MSAL bajo CSP no está automatizada porque la política solo admite el tenant de Microsoft. |
| `limite` | Validado | 120 peticiones por minuto: 120 respuestas correctas y la 121 con 429, en local y CI el 2026-11-06 ([run 42237288900](https://github.com/lanuzalorenzo/comicteca/actions/runs/42237288900)); la prueba negativa de `X-Forwarded-For` se hizo en local y contenedor el 9 de noviembre y sigue pendiente en CI. |
| `problemdetails` | Validado | una excepción no controlada devuelve 500 con `application/problem+json`; CI del 2026-11-06 ([run 42248091775](https://github.com/lanuzalorenzo/comicteca/actions/runs/42248091775)). |
| `salud` | Validado | `/health` responde sin token y sin datos de la colección; prueba de contrato en local y en el CI del 14 de noviembre de 2026 ([run 43585948696](https://github.com/lanuzalorenzo/comicteca/actions/runs/43585948696)). |
| `permisos-workflow` | Validado | `permissions:` explícito en cada workflow, sin `write-all`: `contents: read` en el CI, `security-events: write` solo en SAST e imágenes, `packages: write` e `id-token: write` solo al publicar, `issues: write` solo en la puerta de CodeQL y `contents`/`pull-requests: write` solo en el auto-merge. `ci.yml` en el run 45377655256 (24/11), la puerta en el 45010050827 (22/11), la publicación en el 45436507329 (24/11) y el auto-merge en las PR #27 y #43. |
| `secretos` | Validado | Gitleaks sobre el historial completo en cada push y PR ([run 42697799507](https://github.com/lanuzalorenzo/comicteca/actions/runs/42697799507)); el hook local de cada clon es la barrera anterior al push. |
| `sast` | Validado | CodeQL `security-extended` con SARIF ([run 43246451547](https://github.com/lanuzalorenzo/comicteca/actions/runs/43246451547)) y `codeql-gate.yml`, que abre un issue con las alertas abiertas y lo cierra al volver a cero. |
| `sca` | Validado | Trivy sobre las dos imágenes, bloqueante en `CRITICAL,HIGH` con corrección, en el run de `main` del 24 de noviembre de 2026 ([45377655256](https://github.com/lanuzalorenzo/comicteca/actions/runs/45377655256)), que ya construye la base `nginx:1.30.7-alpine` con `libxml2` 2.13.9-r3 (cambio del 22 de noviembre); `npm audit --audit-level=high` en el mismo CI. |
| `contenedor` | Validado | cada Dockerfile usa un usuario no privilegiado: `USER $APP_UID` en la API y `USER nginx` en la web; el CI comprueba que la web no corre como root con `id -u` (run 43246451547, 12 de noviembre de 2026) y valida además `nginx -t` sobre la imagen final. |
| `dependabot` | Validado | `.github/dependabot.yml` y `dependabot-auto-merge.yml`, que fusionan parche y menor con los siete checks en verde; PR #27 y #43 fusionadas por el flujo. |
| `main` | Validado | ruleset `main` (id 27066653) activo y comprobado el 2026-11-24: pull request obligatoria, los siete checks con rama actualizada, historial lineal y fusión solo por squash. |
| `iac` | Validado | `bicep build` sin avisos, nombres desde la función `nombre` y Trivy `azure-arm` bloqueante sobre el ARM compilado; run de `main` del 2026-11-24 ([45377655256](https://github.com/lanuzalorenzo/comicteca/actions/runs/45377655256)). Desplegada en `rg-comicteca-dev` el 2026-11-28. |

## Despliegue

No se crean ni se cambian recursos de Azure sin autorización explícita; la web se publica sola al fusionar en `main`, por decisión del propietario. Static Web Apps, Container Apps, Azure SQL y Log Analytics tienen su IaC en [`infra/`](infra/README.md), compilada y escaneada en el CI; Functions para el aviso diario sigue en diseño, en la fase 3. La decisión está en el [ADR 0003](docs/adr/0003-hospedaje-de-la-api.md). La pila está desplegada desde el 2026-11-28 en `rg-comicteca-dev`: la web sirve la dirección publicada, la API está sana con la colección real del propietario (recuento no publicado), las cabeceras se midieron y la sesión real con la cuenta permitida quedó probada el 29 de noviembre de 2026, con la copia automática de la base restaurada y comprobada ese mismo día, y el gasto medido del mes fue de 0 € de aplicación más 0,06 € puntuales atribuidos a la verificación de la copia.

El workflow `SWA` (`.github/workflows/swa.yml`) publica la web de forma automática en cada fusión a `main`; a mano, `workflow_dispatch` permite indicar otra URL de API. Publica con `scripts/preparar-swa.py`, que inyecta el origen de la API y los hashes de la CSP, y se mide con `scripts/comprobar-swa.sh <url>`. El token `AZURE_STATIC_WEB_APPS_API_TOKEN`, el origen de la API (`SWA_API_URL` o el `api_url` del disparo manual) y las variables de sesión se configuran en el entorno `swa` de GitHub; sin ellos no publica. El entorno solo acepta despliegues desde la rama `main`; la barrera es el ruleset de `main` —PR, los siete checks, rama actualizada e historial lineal—, no una aprobación por despliegue.

## Commits

Formato: `type(scope): imperative summary in English`. Scopes: `api`, `web`, `android`, `data`, `tests`, `docs`, `repo`, `deps`. Tipos: `feat`, `fix`, `docs`, `refactor`, `test`, `chore`. Asunto imperativo, conciso y en inglés. El título de la PR y el commit de squash siguen el mismo formato; Dependabot se normaliza a `chore(deps): bump ...`.

## Cambios y autorización

- No se escriben credenciales ni cadenas reales. El hook de Gitleaks y el CI son la red, no la excusa para saltarse la regla.
- Commit y push requieren autorización explícita del propietario, aunque el agente pueda hacerlos.
- Los cambios entran por rama y pull request: `main` no admite push directo.
- Un cambio de más de un archivo, o que toque reglas, CI, seguridad o publicación, pasa por el revisor antes de commitear.
- Si un cambio contradice un ADR o una cifra de `capacidades.md`, se actualizan en el mismo lote. No se deja la documentación mintiendo.
- No se reescribe el historial para ocultar errores: si aparece un dato sensible, se rota, se sanea el estado actual y se documenta la exposición. La reescritura del 3 de noviembre ya ocurrió y queda explicada en §Público y privado; no se repite sin el mismo procedimiento.

## Integración continua

El repositorio es público y el CI se comporta como tal. `.github/workflows/ci.yml` ejecuta siete trabajos en cada push y en cada PR:

- **Compilación y pruebas:** la acción `dotnet` de `lanuzalorenzo/core` restaura, compila en Release con los avisos como errores, verifica el formato y ejecuta `dotnet test`. Publica el `.trx` y declara `packages: read` para el feed `LL.*`.
- **Documentación:** la acción `check-links` de `lanuzalorenzo/core` valida los enlaces relativos y las anclas.
- **Interfaz:** la acción `browser-e2e` de `lanuzalorenzo/core` instala Chromium, arranca el emisor OIDC de prueba, la API y la web con una base temporal y ejecuta `tests/e2e` a 375 px con sesión. También restaura los paquetes con `packages: read`.
- **Secretos:** la acción `gitleaks` de `lanuzalorenzo/core` escanea el historial completo.
- **Dependencias:** auditoría de paquetes NuGet directos y transitivos, que hoy solo informa, informe de paquetes desactualizados, que tampoco bloquea, y de las dependencias npm de la prueba de interfaz con `npm audit --audit-level=high`, que falla con altas y críticas. El trabajo que restaura declara `packages: read`.
- **Análisis estático:** la acción `sast` de `lanuzalorenzo/core` ejecuta CodeQL con `security-extended` sobre C# y publica el SARIF; el mismo trabajo compila la IaC de `infra/` con Bicep, comprueba que sus nombres salen de la función `nombre` y escanea el ARM resultante con Trivy en modo `azure-arm`. Declara `security-events: write` para los dos SARIF.
- **Imágenes:** la acción `check-sshd-baseline` revisa los Dockerfiles, se construyen la API y la web y la acción `scan` pasa Trivy sobre cada imagen publicando su SARIF. Un paso comprueba con `id -u` que la web no arranca como root.

La imagen de la API y la de la web se publican en GHCR con `.github/workflows/container-publish.yml`, que recorre una matriz con las dos: construye con `container-publish@v1.11` de `lanuzalorenzo/core`, genera el SBOM CycloneDX de cada artefacto publicado, lo ata a su imagen con `cosign` —firma y atestación— y verifica las dos cosas en el mismo trabajo. En una PR solo construye; publica al llegar a `main`. `compose.imagen.yaml` arranca la API por digest, sin construir, para probar el artefacto que se firmó; la web no se sirve desde su imagen en ningún entorno.

Dependabot agrupa cada lunes las actualizaciones de NuGet, npm y las acciones. El flujo automático fusiona las de parche y minor con los siete checks en verde; las major quedan para revisión. El registro `github-packages` de `dependabot.yml` usa el secreto de Dependabot `LL_PACKAGES_TOKEN`, un PAT con `read:packages`, para proponer también actualizaciones de `LL.*`. La primera ejecución con `GITHUB_TOKEN` falló porque Dependabot no resuelve ese token; desde el 07/11 usa el secreto `LL_PACKAGES_TOKEN` y `nuget in /.` ya no falla por credenciales.

La protección de `main` es la misma regla que en el resto de repositorios públicos: un ruleset `main` con pull request obligatoria, los siete checks del CI, rama actualizada, historial lineal y sin bypass, y la fusión solo por squash. Se comprueba con `gh api repos/lanuzalorenzo/comicteca/rulesets`. El análisis estático y las imágenes entraron en el ruleset el 12 de noviembre de 2026, con su primer run en verde. El hook local de Gitleaks sigue siendo obligatorio en cada clon: protege antes del push, no después.

## Plataforma compartida

Las acciones de `lanuzalorenzo/core` y los paquetes `LL.*` de `shared-dotnet` se consumen por versión publicada y fijada; no se copia su código. La versión de .NET, las actualizaciones mayores y las dependencias directas y transitivas siguen la [política de plataforma](https://github.com/lanuzalorenzo/core/blob/main/docs/versiones-y-dependencias.md): LTS, mayores de la familia bloqueados y pin de transitivas en el centro.

Un control que falte se resuelve en la plataforma, no aquí: si es general y ya está validado en esta aplicación, sube al paquete o a la acción con su prueba, en genérico y sin datos ni referencias a este repositorio. Si depende de la aplicación, se queda, y el motivo va en el commit; el ADR es para una decisión estructural. Una versión nueva se adopta en su propio cambio, con el CI en verde y después de estar en verde en el banco de pruebas; no se usan rangos flotantes. El cuándo, la lista de sitios que se tocan y la evidencia que cierra el cambio están en el [ADR 0008](docs/adr/0008-politica-de-versiones.md).

## Decisiones abiertas

Estas las decide el propietario, no el agente:

- **Edición especial:** hoy se guarda como serie aparte. Si debe colgar de su serie, cambia el modelo.
- **Tomo único:** se representa como serie con un solo tomo sin número.
- **Serie con dos editoriales:** hoy se parte en dos series. Se unifica cuando aparezca el caso.
- **Huecos:** se calculan al mostrar; no se guardan.
- **Colección real en el despliegue:** decidido y hecho el 2026-11-28. La instancia usa la colección real del propietario y el repositorio, el conjunto inventado. No se publican cifras ni nombres; el pie declara que es una aplicación personal.
- **Género:** no está en el modelo ni en la exportación. Se decide si entra en la ficha de la Biblioteca con datos propios; hasta entonces el listado filtra por editorial y texto, no por género.
- **Biblioteca y alta:** la Biblioteca de cómics de Comicteca es la fuente de verdad y la colección solo referencia fichas que existen; no se da de alta un tomo que no esté en la Biblioteca ni se depende de aplicaciones o servicios de terceros. Decidido en el [ADR 0018](docs/adr/0018-biblioteca-fuente-de-verdad.md) y el [ADR 0015](docs/adr/0015-isbn-ean-alta-asistida.md): Biblioteca mantenida por un procedimiento aparte, EAN-13 normalizado y único cuando la ficha lo trae, búsqueda local en la colección, búsqueda de ficha en la Biblioteca, alta confirmando una ficha existente y lector de códigos en la etapa 3. La etapa 1 de la Biblioteca queda **Parcial**: dominio, contrato de alta, migración SQLite y contrato y endpoints de lectura de la Biblioteca —búsqueda local por código normalizado, búsqueda por título, colección, editorial o número y ficha por identificador— **Validado** en local el 22 de diciembre de 2026; el alta de tomo solo con ficha existente, el rechazo estricto de campos ajenos, la lectura de catálogo derivada y la baja que conserva la ficha están **Parcial** —dominio, Application y API validados en local el 22 de diciembre de 2026—, pendiente la interfaz de alta desde la Biblioteca en web y Android; la normalización y la búsqueda en web y Android siguen pendientes; en SQL Server solo está generado y comprobado el script, pendiente de aplicar en Azure SQL; la conciliación de la colección con la Biblioteca está **Parcial** —caso de uso, cuarentena de solo lectura con código EAN/ISBN, retirada de la entrada obsoleta al resolverse y endpoints `POST /api/conciliacion` y `GET /api/cuarentena` validados en local el 22 de diciembre de 2026 con SQLite temporal—, la pantalla de cuarentena está **Validado** en web con la e2e del 22 de diciembre de 2026 y **Parcial** en Android (cliente y ViewModel con 142 pruebas y la pantalla recorrida con sesión en la e2e del emulador el 22 de diciembre de 2026 contra el emisor de prueba; faltan el login con la cuenta real y la prueba en un móvil físico), y faltan la interfaz para lanzar la conciliación, aplicar las migraciones en Azure SQL, conciliar la colección real y exponer en API y pantallas el mantenimiento de la Biblioteca; el caso de uso de importación (`IMantenimientoBiblioteca`/`EfMantenimientoBiblioteca`) está implementado y probado en local.
