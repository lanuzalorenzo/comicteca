# Guía para agentes: Comicteca

Herramienta personal para llevar la colección de cómics y, más adelante, avisar de las novedades de las series que sigo. Nace como uso propio: no es un producto para terceros y lo que queda en el repositorio es el conjunto inventado de demostración. La pila local usa la colección real del propietario desde un CSV montado fuera de Git; el repositorio no.

> **Estrategia vigente (28 de diciembre de 2026):** Comicteca se sirve solo en la red de casa con Docker local y autenticación por clave local. El [ADR 0022](docs/adr/0022-migracion-a-docker-local.md) registra la migración desde Azure y Entra ID, que se retiraron del código, el CI y la documentación junto con SQL Server, Static Web Apps, Container Apps, la telemetría de nube y las fuentes externas; los recursos de Azure se borraron el 28 de diciembre de 2026. El [ADR 0020](docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) fija el modelo: el Catálogo local es propio y guarda colecciones, obras y fichas; la cuenta solo asocia fichas existentes con `Tengo` y `Leído` independientes, sin crear fichas desde la cuenta. El estado de validación y lo que falta por comprobar están en §Estados.

## Propósito y alcance

- **Ahora:** mantener el Catálogo propio por API y pantallas con alta, edición, baja con confirmación e importación CSV; consultar «Mi colección» como agrupación derivada del Catálogo; marcar «Tengo» y «Leído» independientes sobre fichas existentes (incluido «Leído» sin «Tengo»); buscar por EAN/ISBN y escanear con cámara local; revisar la cuarentena y conciliar una colección heredada contra el Catálogo. La cuenta no crea fichas, series ni tomos ni ofrece alta libre.
- **Después:** detectar novedades por serie, huecos en la numeración y avisos periódicos; separar varias cuentas en la fase 5. Retirar las tablas antiguas de colección cuando la migración esté verificada y no queden lectores.
- **Fuera:** catálogo colaborativo, mercado de segunda mano, cuentas de terceros, redes sociales, integraciones con fuentes externas, servicios en la nube.

Cada paso se cierra antes de abrir el siguiente. Un diseño sin ejecutar no es una validación.

## Papel en el conjunto

Es la aplicación principal del portfolio. El banco de pruebas es [`lab-api-local-azure`](https://github.com/lanuzalorenzo/lab-api-local-azure), donde se estrenan los paquetes `LL.*`, los patrones de infraestructura y el diseño asíncrono.

- Nada entra aquí en beta ni sin pasar antes por el CI del banco de pruebas.
- Se presenta como aplicación de uso propio con disciplina de producción, nunca como producto ni como catálogo.
- La pila local y su copia están **Validadas** en local el 27 de diciembre de 2026: `docker compose up` arranca API y web sanas, sirve la colección real desde el CSV montado, y la copia y restauración se prueban en un volumen limpio. El aviso de novedades sigue **Diseño**.

## Arquitectura

- `src/Comicteca.Domain`: entidades e invariantes. Sin dependencias. Incluye la etapa 1 de la Biblioteca (`Biblioteca`, `ColeccionBiblioteca`, `ObraBiblioteca`, `FichaBiblioteca`, `CodigoEan` y `FilaEnCuarentena`), la asociación de cuenta (`AsociacionCuenta`, con `CuentaId`, `FichaBibliotecaId`, `Tengo` y `Leido`, única por cuenta y ficha, con `false/false` prohibido y borrado al quitar ambas marcas) y la auditoría ampliada con `alta-asociacion`, `cambio-asociacion` y `baja-asociacion`.
- `src/Comicteca.Application`: DTOs y puertos de lectura y escritura. Solo depende de `Domain`. Separa el mantenimiento del Catálogo (`IMantenimientoBiblioteca`), la lectura de «Mi colección» (`IMiColeccionReader`, `ConsultaMiColeccion`, `MiColeccionDto`), los estados de cuenta (`IEstadoCuentaWriter`), la conciliación (`IConciliacionColeccion`) y la cuarentena (`ICuarentenaReader`). Conserva temporalmente `ISerieReader`/`ISerieWriter` y DTOs antiguos como puente heredado, sin registrarlos en la API.
- `src/Comicteca.Infrastructure`: EF Core sobre SQLite, la carga inicial del CSV y los adaptadores de lectura y escritura —`EfBibliotecaReader`, `EfMantenimientoBiblioteca`, `EfMiColeccionReader`, `EfEstadoCuentaWriter`, `ReclamacionDeCuenta`, `EfConciliacionColeccion`, `ValidadorImportacionBiblioteca`, `LectorCsvBiblioteca` y `EfCuarentenaReader`—. `CsvSeeder` siembra fichas del Catálogo y asociaciones con `Tengo = true` y `Leido` según la quinta columna del CSV; no crea `Serie`/`Tomo`. `ReclamacionDeCuenta` pasa al arrancar las asociaciones del marcador `cuenta-migrada` a la cuenta local `propietario` en una transacción, descartando duplicados. La migración `QuitarFuentesExternas` retiró las tablas de fuentes externas.
- `src/Comicteca.Api`: host mínimo con `/health`; «Mi colección» (`GET /api/mi-coleccion` y `GET /api/mi-coleccion/{obraId}?editorial=`); estados de cuenta (`PUT /api/cuenta/fichas/{id}/estado` con `{tengo, leido}` obligatorios, rechazo de campos extra, 404 si la ficha no existe y borrado de la asociación con `false/false`); búsqueda de Catálogo por código (`GET /api/catalogo/por-codigo/{codigo}`); lectura y mantenimiento del Catálogo (`GET/POST /api/biblioteca/fichas`, `GET/PUT/DELETE /api/biblioteca/fichas/{id}`, `POST /api/biblioteca/importacion`); conciliación (`POST /api/conciliacion`), cuarentena de solo lectura (`GET /api/cuarentena`) y auditoría (`GET /api/auditoria`). Son trece rutas de negocio más `/health`. Las rutas antiguas `GET/POST /api/series`, `GET/DELETE /api/series/{id}`, `POST/DELETE /api/series/{id}/tomos`, `GET /api/tomos/por-codigo/{codigo}` y `POST /api/biblioteca/fichas/{id}/coleccion` están retiradas y responden 404 con sesión. La única autenticación es la clave local (`Autenticacion:TokenLocal`); la API no arranca sin ella.
- `src/Comicteca.Web`: Blazor WebAssembly servido por nginx en la pila local. Consume la API por HTTP; no referencia capas del servidor. Portada «Mi colección» con búsqueda EAN/ISBN y escáner visibles de entrada, detalle de obra `/obra/{ObraId}?editorial=` con `Tengo`/`Leído` por ficha, Catálogo en `/biblioteca` sin «Lo tengo» ni alta libre, cuarentena en `/cuarentena`, diagnóstico, privacidad y acceso en `/acceso`. La clave se guarda en `localStorage` como `comicteca.clave`.
- `src/Comicteca.Client`: DTOs, rutas, formato, validación y reglas de presentación compartidos con la web y Android; incluye `MiColeccion.cs` (`MiColeccion`, estilos y textos de estados y errores), `Biblioteca.cs` (Catálogo, mantenimiento, importación y búsqueda por código) y `Cuarentena.cs`. La normalización EAN/ISBN está en `Validacion.NormalizarCodigo` —quita espacios y guiones, acepta EAN-13, ISBN-10 con `x` minúscula y UPC-A, y valida el dígito de control EAN-13—; la API referencia este proyecto para normalizar y validar el código y los DTOs, sin arrastrar dependencias de red: `Microsoft.Extensions.Http.Resilience` va con `PrivateAssets=all` y la web y `App.Core` la declararon en sus proyectos. El filtrado y el corte los hace la API. No depende de la web ni de MAUI.
- `src/Comicteca.App.Core`: cliente HTTP, sesión local (`SesionPagina` con el estado del menú de cuenta superpuesto y su descripción accesible), ViewModels de «Mi colección», detalle de obra (`ObraViewModel`), cuarentena y Catálogo (`BibliotecaViewModel`), búsqueda por código, interfaz `IEscannerDeCodigo` con `EscanerNoDisponible` de reserva, telemetría y registro del cliente Android. `net10.0` sin MAUI; se prueba en Linux.
- `src/Comicteca.App`: cliente Android en .NET MAUI (`net10.0-android`): XAML, SecureStorage, permiso `CAMERA`, vista del lector con `ZXing.Net.Maui.Controls` 0.10.4 y plataforma. `CabeceraApp` incluye el formulario de clave local en línea, `MenuCuenta` superpuesto (`NavegacionApp` evita apilar dos veces la misma página), `PrivacidadPage` y filtros plegables en `InicioPage` y `BibliotecaPage`; `PieApp` se retiró. No está en `Comicteca.slnx`; tiene sus propios workflows: `.github/workflows/android.yml` para el CI de PR y `.github/workflows/android-e2e.yml` para la e2e de emulador, manual y nocturna.
- `tests/Comicteca.App.Tests`: pruebas del núcleo Android con xUnit, coverlet y un servidor HTTP falso. Tampoco está en `Comicteca.slnx`.
- `tests/Comicteca.Tests`: invariantes de dominio y contrato HTTP.
- `tests/Comicteca.Client.Tests`: pruebas del contrato compartido —formato, presentación del listado, validación, errores y reintento de lectura— con umbral del 80 % de línea.

Regla de dependencias: `Domain ← Application ← Infrastructure ← Api`; la arista acotada `Api → Client` existe solo para normalizar y validar el código, sin propagar dependencias de red —`DependenciasDeRedTests` comprueba que el grafo compilado de la API no lleva `Microsoft.Extensions.Http.Resilience` ni `Polly` y que el paquete es privado en `Client`—. No la debilites: la web y Android consumen el contrato de `Comicteca.Client`; no se duplican DTOs, rutas ni validación entre clientes. La capa `Application` mantiene sus propios DTOs para no depender del cliente; `ContratoDelListadoTests`, `ContratoDelTomoPorCodigoTests`, `ContratoDeLaBibliotecaTests` y `ContratoDeLaCuarentenaTests` comprueban que lo que serializa el servidor se lee con el contrato del cliente.

La persistencia es SQLite con migraciones de EF Core (Code First): el modelo se escribe en C# y la base se genera desde ahí. No se edita la base a mano. La base (`*.db`) no se versiona. El CSV se copia a la salida del proyecto de API; su ruta se cambia con `Datos:RutaCsv`, y en la pila local se monta en `/import/coleccion.csv`. La separación de capas, los agregados, los objetos de valor y los puertos se detallan en el [ADR 0016](docs/adr/0016-capas-y-ddd.md).

Toda lectura nueva que haga varias consultas EF sobre el mismo contexto debe usar `LecturaEnUnaConexion` y añadir o ampliar una prueba que cuente aperturas y cierres; la agrupación de conexiones se desactivó cuando la base era remota y hoy el contrato de conexión única se conserva con pruebas. Las escrituras nuevas que comprueben y guarden usan transacción explícita.

La búsqueda exacta por código está en `GET /api/catalogo/por-codigo/{codigo}`: exige la misma autenticación que el resto de la API, normaliza y valida la entrada con `Comicteca.Client`, responde 400 con el motivo en `errors.codigo` si no es un código válido, 404 si el EAN válido no está en el Catálogo y 200 con `FichaConEstadoDto` —la ficha de solo lectura y los estados `Tengo` y `Leido` actuales de la cuenta—. No consulta servicios externos: busca el EAN-13 canónico de `FichaBiblioteca`. La búsqueda y el escáner son visibles de entrada en web y Android, con la misma normalización y el lector local de códigos: en web `BarcodeDetector` con respaldo `@zxing/library` 0.21.3 (Apache-2.0) empaquetado en `js/zxing.min.js` con su licencia, servido desde el propio origen y sin CDN, previa `Permissions-Policy: camera=(self)` y CSP ajustada, pidiendo cámara solo al pulsar «Escanear código»; en Android permiso `CAMERA` con `uses-feature android.hardware.camera required=false`, solicitado al pulsar, lectura en el dispositivo con `ZXing.Net.Maui.Controls` 0.10.4 (MIT) en `EscanerPage` tras `IEscannerDeCodigo` y caída a entrada manual, deteniendo la cámara al leer, cancelar o cerrar. Escanear solo busca y confirma: nunca crea fichas ni tomos. Faltan probar la cámara real en navegador y móvil físico y la ejecución en un móvil físico y tableta; en web, HTTP fuera de `localhost` no es contexto seguro para `getUserMedia`.

La lectura del Catálogo está en `IBibliotecaReader` (`Comicteca.Application`) con `EfBibliotecaReader` (`Comicteca.Infrastructure`) y DTOs de solo lectura `FichaBibliotecaDto` y `PaginaDeFichasBibliotecaDto`. `GET /api/biblioteca/fichas/{id}` devuelve la ficha o 404; `GET /api/biblioteca/fichas` busca por `codigo` (normalizado con `Validacion.NormalizarCodigo`, 400 con motivo si no es válido, 404 solo si el EAN válido no existe en el Catálogo; si existe y otro filtro combinado no deja resultados, responde 200 con página vacía), `titulo`, `coleccion`, `editorial` (contiene, sin distinguir mayúsculas) o `numero` (positivo; 400 con motivo si no lo es o si una cadena supera la longitud del modelo), con la paginación del listado (24 por defecto, máximo 100, página ajustada). `ConsultaDeBiblioteca.Crear` valida que el código sea un EAN-13 normalizado y que el número sea positivo. Exige autenticación, lee sin seguimiento y no expone campos editables de la colección ni estados de cuenta.

El mantenimiento del Catálogo está en `IMantenimientoBiblioteca`/`EfMantenimientoBiblioteca`, `ValidadorImportacionBiblioteca` y `LectorCsvBiblioteca`: `POST /api/biblioteca/fichas` crea con 201 y `Location`; `PUT /api/biblioteca/fichas/{id}` corrige, normaliza el código y actualiza en la misma transacción el código derivado de los tomos heredados enlazados; `DELETE /api/biblioteca/fichas/{id}` borra con 204, elimina sus asociaciones de cuenta para no impedir la administración y devuelve 409 si algún tomo heredado referencia la ficha con el mensaje «La ficha está vinculada a un tomo heredado y no se puede borrar.»; `POST /api/biblioteca/importacion` acepta CSV —cabecera fija `Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan`— o JSON de hasta 1 MB, es atómico y, si se rechaza, devuelve 400 `ValidationProblem` con errores agrupados por campo camelCase y textos `Fila N: motivo`, nunca 409; los duplicados por EAN o clave natural de alta y edición devuelven 409 y los errores de validación 400 con claves camelCase. La UI conserva compatibilidad defensiva con la forma antigua `200 Importada=false` y `Errores`, que la API actual nunca emite. `POST /api/biblioteca/fichas/{id}/coleccion` está retirada: la cuenta ya no añade tomos desde una ficha, sino que marca `PUT /api/cuenta/fichas/{id}/estado`. La web y Android tienen pantalla de Catálogo con consulta, ficha, alta, edición, baja con confirmación e importación CSV, sin «Lo tengo»; la web permite pegar o cargar un archivo CSV de hasta 1 MB y limpia filtros y banners de código antes de recargar, mientras que Android pega texto CSV —sin selector de archivo del sistema— y recarga sin filtros de código ni número.

Las asociaciones de cuenta viven en `AsociacionCuenta` (`Comicteca.Domain`) con `EfMiColeccionReader` y `EfEstadoCuentaWriter` (`Comicteca.Infrastructure`). `GET /api/mi-coleccion` pagina y filtra por texto y editorial los grupos por `(ObraId, Editorial)` de la cuenta; cada `GrupoMiColeccionDto` lleva `Tengo` y `Leido` del grupo y `Total` como fichas del Catálogo de esa obra y editorial, y la página incluye `Total` de grupos y `TotalTengo`/`TotalLeido` globales de la cuenta sin filtrar. `GET /api/mi-coleccion/{obraId}?editorial=` exige `editorial` no vacía (400 en `errors.editorial` si falta) y devuelve todas las fichas del Catálogo de esa obra y editorial con sus estados; 404 si no hay obra o fichas. `PUT /api/cuenta/fichas/{id}/estado` recibe `{tengo, leido}` obligatorios (400 si faltan o hay campos extra en `errors.campos`), 404 si la ficha no existe y 200 con `EstadoCuentaDto`; las cuatro combinaciones son válidas, incluido `leido` sin `tengo`, y `false/false` borra la asociación y responde `false/false`. La auditoría usa las operaciones `alta-asociacion`, `cambio-asociacion` y `baja-asociacion` sobre la entidad `AsociacionCuenta`, y el evento 124 de `RegistroDeEscrituras` registra `EstadoDeCuentaGuardado` con el alcance `ficha.id` y sin carga. La migración `AsociacionesCuenta` (SQLite `20261226102237`) crea la tabla con índice único `(CuentaId, FichaBibliotecaId)`, FK restrictiva a `FichaBiblioteca` y backfill SQL de una asociación por `FichaBibliotecaId` distinto de `Tomos` con cuenta `cuenta-migrada`, `Tengo = true` y `Leido = false`. Al arrancar, tras `CsvSeeder`, `RecuperacionDeColeccionHeredada` convierte los `Tomos` con `FichaBibliotecaId` nulo en fichas del Catálogo —reutilizando la ficha existente por EAN o clave natural y creando la colección «Colección migrada» si hace falta—, los enlaza, limpia `NumeroHeredado` y `EdicionHeredada`, elimina los `Tomos` duplicados sin enlace y crea una asociación `cuenta-migrada` con `Tengo = true` y `Leido = false` solo si la ficha no tiene asociación; es idempotente y no recrea asociaciones borradas. Después, la API reclama esas filas a la cuenta local `propietario` con transacción y borra el duplicado si la cuenta ya tenía la ficha. La web tiene portada «Mi colección», detalle `/obra/{ObraId}?editorial=` y Catálogo en `/biblioteca`; Android tiene `InicioPage`, `ObraPage` y `BibliotecaPage`, sin `SeriePage` ni `SerieViewModel`.

La conciliación de la colección está en `IConciliacionColeccion` (`Comicteca.Application`) con `EfConciliacionColeccion` (`Comicteca.Infrastructure`), `LectorCsvColeccion`, `ValidadorConciliacion` e `ICuarentenaReader`/`EfCuarentenaReader`. `POST /api/conciliacion` acepta un cuerpo vacío, un objeto JSON `{ "csv": "..." }` —la clave `csv` se reconoce sin distinguir mayúsculas, no puede repetirse y cualquier campo extra da 400 en `errors.campos`— o un CSV crudo con `Content-Type: text/csv` o `text/plain`; el CSV tiene cabecera `Serie,Editorial,Numero,Edicion` y una quinta columna opcional `Codigo` (también se aceptan como alias `CodigoEan` e `Isbn`) con el EAN/ISBN, que se normaliza con `Validacion.NormalizarCodigo` y se valida con `CodigoEan`. El límite general de 16 KB por cuerpo se eleva a 1 MB solo en `POST /api/conciliacion` y en `POST /api/biblioteca/importacion`, para que quepan los CSV completos. Antes de escribir se validan todas las filas y los errores vuelven como 400 con claves camelCase (`datos`, `csv`, `campos`, `cabecera`, `fila`, `codigo`, `numero`, `serie`, `editorial`, `edicion`); un lote inválido no escribe nada. Cada fila heredada y cada fila del CSV se resuelve primero por EAN/ISBN único y, si no hay coincidencia, por título, editorial y número únicos, sin distinguir mayúsculas ni espacios exteriores. Las confirmadas se enlazan a su ficha —las heredadas en el mismo `Tomo`, limpiando número y edición heredados; las del CSV crean o reutilizan la `Serie` y crean un `Tomo` enlazado como puente transitorio— y, con la cuenta de la petición, crean o actualizan la `AsociacionCuenta` con `Tengo = true` conservando el `Leido` existente; las no resueltas o ambiguas se conservan en `Cuarentena` —retirándolas de `Tomos` si eran heredadas, sin perder sus datos ni su código EAN/ISBN y eliminando las series que quedan vacías—, deduplicadas por serie, editorial, número, edición y código. Cuando una fila antes no resuelta se resuelve más tarde, su entrada obsoleta se retira de `Cuarentena` sin borrar las filas aún no resueltas. La conciliación no crea ni modifica fichas de Catálogo, no cuenta la cuarentena como colección ni Catálogo y es idempotente: repetirla no duplica enlaces, asociaciones ni filas de cuarentena. `FilaEnCuarentena.MarcaSinConciliar` fija el texto `sin conciliar` y `GET /api/cuarentena` devuelve `FilaCuarentenaDto` de solo lectura con esa marca y el campo `Codigo`.

La etapa 1 de la Biblioteca tiene dominio y mapeo EF probados y migración aplicada y verificada en SQLite. La migración no borra filas: `FichaBibliotecaId` queda nullable en persistencia para conservar filas heredadas en `Tomos` junto con `NumeroHeredado` y `EdicionHeredada` hasta la conciliación, mientras el dominio exige ficha; `Cuarentena` se crea vacía y su columna `Codigo` nullable conserva el EAN/ISBN de la fila cuando lo trae. `Serie` y `Tomo` se conservan temporalmente para la migración y la conciliación, pero las rutas que los exponían están retiradas. El lector antiguo `TomoDto` queda como código heredado de las pruebas; la API nueva expone `FichaConEstadoDto` en `/api/catalogo/por-codigo/{codigo}`, `GrupoMiColeccionDto`/`ObraMiColeccionDto` en `/api/mi-coleccion` y `EstadoCuentaDto` en `/api/cuenta/fichas/{id}/estado`. La conciliación de heredados está validada en local, su cuarentena se consulta en web y Android, y sigue faltando la interfaz para lanzar la conciliación.

Las herramientas de EF se restauran con `dotnet tool restore`. Para añadir una migración de SQLite:

```bash
dotnet ef migrations add Nombre --project src/Comicteca.Infrastructure --startup-project src/Comicteca.Api --output-dir Migrations
```

No hay otro proveedor de base de datos.

## Dos clientes, un contrato

La web y el cliente Android son dos clientes del mismo API. El contrato, el modelo y las reglas de interfaz son uno solo.

- Todo cambio de modelo, endpoint, validación, mensaje o patrón de pantalla se aplica a la web y a la app en el mismo lote; un ítem no se cierra con uno solo. Si uno queda pendiente, el estado lo dice y no se marca Validado.
- «Mi colección», el detalle de obra, la cabecera y el pie, los estados de carga y error y las confirmaciones se mantienen equivalentes. Las diferencias son solo de plataforma: Razor frente a XAML, `localStorage` frente a `SecureStorage`.
- La misma exigencia de seguridad, rendimiento, observabilidad y pruebas se aplica a los dos. No hay cliente de segunda: si un control entra en la app —`SecureStorage`, trimming, logs sin PII, métricas, cobertura—, se revisa el equivalente en la web —AOT y compresión, diagnóstico, cobertura— y se anota la diferencia de plataforma.
- Cada ítem de cliente se escribe para los dos; si solo se cumple en uno, queda **Parcial** y lo dice. La web no hereda el estado de la app ni al revés.
- El contrato compartido —DTOs, rutas, formato y validación— vive en `Comicteca.Client`, que referencian la web y `Comicteca.App.Core`; la API referencia solo la normalización y validación del código, sin propagar las dependencias de red del cliente; lo específico de plataforma se queda en su proyecto.
- El reintento de lectura comparte política: la web y Android usan `Microsoft.Extensions.Http.Resilience` y ambos excluyen `POST`. La web encadena `ReintentoDeLectura` tras el portador del token —un reintento fijo de 300 ms para `GET` ante red o 5xx, con 7 pruebas—; Android añade jitter, cortocircuito y tiempo máximo, con dos pruebas propias: un `POST` que falla por red se intenta una vez y un `GET` con 5xx se intenta tres.
- Un control general que falte se resuelve en `shared-dotnet` o en las acciones de `core`, como el resto; no se copia. Los paquetes estándar —resiliencia, Serilog, OpenTelemetry— se usan por versión fijada y pasan por el CI.
- La documentación de estados distingue web y Android cuando no estén al mismo nivel.

## Código

Se aplica la guía pública [Convenciones de código](https://github.com/lanuzalorenzo/shared-dotnet/blob/main/docs/convenciones-de-codigo.md), que es el estándar del portfolio:

- **DDD pragmático:** invariantes en `Domain` (agregados sin `set` públicos y objetos de valor cuando hay regla), casos de uso y puertos en `Application`, adaptadores en `Infrastructure` y composición solo en el host; sin MediatR, AutoMapper, CQRS genérico ni repositorio genérico sin ADR. Se detalla en el [ADR 0016](docs/adr/0016-capas-y-ddd.md).
- **SOLID:** una responsabilidad por clase, dependencias por constructor, interfaces pequeñas del consumidor, composición frente a herencia, sin service locator ni estado estático mutable; opciones tipadas validadas al arrancar.
- **TDD y pruebas:** todo cambio de comportamiento empieza con una prueba que falla por la razón esperada; rojo-verde-refactor. Dominio y aplicación con dobles, sin red, reloj real ni esperas; infraestructura con base de prueba y fixtures sintéticos; contrato y arquitectura con pruebas propias. Un control nuevo entra con su prueba y no se debilita una prueba para que pase el código.
- **Código limpio y errores:** nombres que dicen intención; funciones pequeñas, retorno temprano, sin código muerto ni comentado; comentar el porqué; sin abstracción especulativa ni duplicación de reglas o validaciones; el borde valida y devuelve ProblemDetails; excepciones solo para invariantes rotas; no capturar `Exception` genérica ni tragar errores.
- **Configuración centralizada:** `Directory.Build.props` fija la compilación común (`Nullable`, `ImplicitUsings`, `TreatWarningsAsErrors`, `AnalysisLevel` `latest-recommended`, `EnforceCodeStyleInBuild`, `NuGetAudit` en modo `all` con `NU1901`–`NU1904` como errores) y `Directory.Packages.props` la única versión de cada paquete con `ManagePackageVersionsCentrally` y `CentralPackageTransitivePinningEnabled` en `true`. Los `.csproj` no repiten esas propiedades ni llevan `Version`; `.editorconfig` solo desactiva un analizador con motivo escrito. Los proyectos que compilan contra un workload que fija sus propios paquetes, como el Android de MAUI (`Comicteca.App`), quedan fuera de `Directory.Packages.props` con `ManagePackageVersionsCentrally` en `false` y el motivo escrito en el `.csproj`; el resto de proyectos usan la versión centralizada.

## Interfaz

- El diseño de la web y Android parte de la identidad de marca: paleta, tipografía, espacio, forma, estados, foco y copy. La web y Android son dos renderizados de una misma especificación; no se inventan tokens, colores, componentes ni patrones por plataforma.
- Toda pantalla nueva o cambio de patrón se especifica por escrito antes de programar: estructura, jerarquía, estados —carga, vacío, error con reintento, éxito—, foco y comportamiento adaptable. La especificación de componentes y pantallas del rediseño vive en `DESIGN.md`; los invariantes de producto siguen aquí y el detalle operativo en `docs/`.
- La comprobación de interfaz se hace sobre capturas o medición real a 320, 375, 768, 1024 y 1440 px; la lectura del CSS, Razor o XAML no aprueba un layout. Sin medición el cambio queda **Parcial**.
- La pantalla principal es «Mi colección»: grupos por obra y editorial derivados del Catálogo con los recuentos de «Tengo» y «Leído» de la cuenta. Cada obra abre `/obra/{ObraId}?editorial=` con todas las fichas del Catálogo de esa obra y editorial, cada una con botones independientes «Tengo» y «Leído». Se permite «Leído» sin «Tengo»; quitar las dos marcas elimina la asociación sin tocar el Catálogo. No hay alta libre de series ni tomos ni ruta `/serie/{id}`; `Serie.razor` y `SerieViewModel` se retiraron.
- «Mi colección» pagina de 24 en 24 y filtra por editorial y texto en la API en un panel a la izquierda en escritorio, plegable con un botón; en móvil ocupa el ancho y se pliega. Cambiar el filtro reinicia la página. La búsqueda por EAN/ISBN y el botón «Escanear» quedan visibles de entrada, fuera del panel plegado.
- Las acciones destructivas viven en el detalle y piden confirmación.
- La cuarentena vive en `/cuarentena`, separada de la colección y del Catálogo, y en `CuarentenaPage` de Android, accesible desde el menú de la cuenta. Muestra las filas «sin conciliar» en solo lectura, con estados de carga, error con reintento, sesión y lista vacía equivalentes; no tiene acciones de editar, borrar, crear ni enlazar ni cuenta filas como colección ni Catálogo.
- El Catálogo tiene pantalla propia equivalente en web (`/biblioteca`) y Android: búsqueda paginada por título, colección, editorial, número y código normalizado, ficha, alta y edición con validaciones y motivo, baja con confirmación que se bloquea con 409 si la ficha está enlazada a un tomo heredado, e importación CSV con errores por fila, campo y motivo y sin cambios si el lote es inválido. Es administración separada de la cuenta y no ofrece «Lo tengo» ni alta en la colección; si una búsqueda por código no encuentra la ficha, explica que no está en el Catálogo y permite ir a administración.
- La búsqueda por código está en «Mi colección» y en el Catálogo en ambos clientes; el campo admite entrada manual y, si se pulsa «Escanear», el lector pide el permiso de cámara en ese momento, lee en el dispositivo y alimenta la búsqueda. Si se deniega, no hay cámara o falla la lectura, se explica y se sigue tecleando el código. Escanear solo busca y confirma: nunca crea un tomo ni una ficha. No hay endpoint de imágenes: vídeo y fotogramas no salen del dispositivo.
- La cabecera lleva la marca y, a la derecha, la cuenta como menú desplegable en web (`<details class="cuenta">`) y como panel superpuesto con scrim en Android (`MenuCuenta`), con Catálogo, Cuarentena, Diagnóstico, Privacidad y Cerrar sesión; la sesión ya no va debajo de la cabecera en cada página. En Android el botón Atrás cierra el menú y al desaparecer la página o perder la sesión se cierra. El pie web es el de la capa de identidad: marca, «Volver arriba» y copyright; no enlaza al repositorio ni a la licencia y declara que es una aplicación personal. Android no tiene pie.
- La pantalla de Privacidad (`/privacidad` en web y `PrivacidadPage` en Android) es equivalente en ambos clientes y accesible desde el menú de la cuenta. En Android los filtros de «Mi colección» y del Catálogo se despliegan con un botón y empiezan plegados; en web el panel de filtros se pliega con su botón y en escritorio queda a la izquierda.
- Sin sesión, la web muestra la entrada con «Iniciar sesión» que lleva a `/acceso`, donde se teclea la «Clave de acceso» y se pulsa «Entrar»; una clave incorrecta muestra «La clave no es correcta.». En Android, «Iniciar sesión» abre el formulario de clave en línea en `CabeceraApp`. Cerrar sesión borra la clave guardada.
- El género no está en el modelo ni en la exportación. No se inventa en la interfaz: se decide si entra en la ficha del Catálogo con datos propios y entra cuando el modelo lo tenga.

## Documentación

| Documento | Qué contiene |
|---|---|
| `docs/adr/` | Decisiones con alternativas y consecuencias |
| `docs/datos.md` | Origen del CSV, limpieza, cifras y límites |
| `docs/capacidades.md` | Qué se puede afirmar y con qué prueba |
| `docs/migracion-local.md` | Registro de la migración de Azure y Entra ID a Docker local |
| `docs/plataforma.md` | Versión de .NET, qué se evaluó y no se usa, y cuándo se revisa |
| `docs/pruebas.md` | Cómo se prueba en local: suite, interfaz, Docker y copia/restauración |
| `docs/android.md` | Cliente Android: configuración, compilación, firma, instalación y límites |
| `docs/modelo-de-amenaza.md` | Amenazas por endpoint, controles y huecos |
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

- `data/coleccion.csv` es el conjunto inventado de demostración: serie, editorial, número y edición. La colección real no está en la copia actual ni en el historial alcanzable: se carga con `Datos:RutaCsv` o `COMICTECA_CSV` y vive en la base SQLite local del volumen `comicteca_datos`. Su recuento no se publica.
- No se añaden fechas de compra o lectura, datos de cuenta ni identificadores de terceros.
- La colección real no se publica ni se copia a repos públicos. No está en la copia actual ni en el historial alcanzable: se reescribió el 3 de noviembre de 2026 para retirarla de todos los commits.
- Los datos vienen de una exportación propia; no se redistribuye catálogo de terceros.

## Público y privado

El repositorio es público desde el 11 de noviembre de 2026. Todo lo que se escribe se publica tal cual, salvo los datos.

| Pieza | ¿Publicable? | Condición |
|---|---|---|
| Código, pruebas y CI | Sí | Sin credenciales ni rutas personales; el handle de GitHub del feed es público y necesario |
| `README.md`, `docs/`, `bitacora/` | Sí | Sin datos reales ni enlaces a repos privados |
| `data/coleccion.csv` | Sí | Es el conjunto inventado de demostración; la colección real no se versiona y vive en la base local |
| `AGENTS.md` | Sí | Es una herramienta del repositorio, no documentación |
| `.opencode/` | No | Herramientas locales, ignoradas por Git |
| `NuGet.config` | Sí | Sin credenciales: lee `%GH_PACKAGES_TOKEN%` del entorno |
| `.env`, `.datos/`, base local, `appsettings.Local.json`, `src/Comicteca.Web/wwwroot/appsettings.Development.json` | No | Ignorados por Git; `.env` guarda la clave local y `.datos/` el CSV real |
| `src/Comicteca.App/appsettings.Local.json`, `src/Comicteca.App/Android.props`, keystore del Android | No | Ignorados por Git; llevan la dirección local de la API y la firma. El repositorio solo versiona marcadores |

**Aviso importante:** el CSV real estuvo en el historial desde el primer commit. El 3 de noviembre de 2026 se reescribió para sustituirlo por el conjunto inventado en todos los commits. Antes de abrir, el 11 de noviembre de 2026, se comprobó que el CSV del árbol era el inventado, que `forkCount` era 0 en la API de GitHub y que Gitleaks no encontraba nada en 56 commits; el CI repite el escaneo sobre el historial completo con el repositorio ya público. Los clones ajenos y los objetos inalcanzables del remoto no se pueden comprobar desde GitHub: si el CSV reaparece en un clon, ya no se corrige desde aquí.

El procedimiento seguido es la guía pública [Pasar un repositorio de privado a público](https://github.com/lanuzalorenzo/core/blob/main/docs/publicar-un-repositorio.md). Lo propio de este repositorio, ya cumplido, queda como referencia: el CSV y las cifras de `docs/datos.md` son los inventados, y ni la documentación ni la bitácora citan la colección real.

La documentación publicada —README, `docs/` y bitácora— no menciona asistentes ni generación automática: el trabajo se firma como propio. `AGENTS.md` es una herramienta y se publica como tal; `.opencode/`, las herramientas locales, no se versiona.

## Identidad visual

Un solo tema, oscuro. La paleta operativa es cerrada y se publica en la capa de identidad fijada a versión (`identidad-v2.3.0`, publicada en `core` el 28 de diciembre de 2026 e implementada y verificada por huellas en local). Web carga `src/Comicteca.Web/wwwroot/identidad/identidad.css` antes de `app.css`; Android replica los mismos tokens en `Colors.xaml` y `Styles.xaml`. Los componentes usan esos tokens, nunca hex literales. Base de marca sin cambios: fondo `#07131e`, superficie de marca `#0e2a47`, texto `#f8fafc`, texto secundario `#a3b8c9`, acento `#38bdf8`, acento hover `#7dd3fc`, acento profundo `#0369a1`. Superficies operativas: hundida `#061019`, tarjeta `#0c243c`, hover `#10334f`, seleccionada `#14405e`. Líneas: separador `#154263` y borde de control `#2782b1`, que solo se usa sobre superficie estática; sobre hover o seleccionada el borde es `--accent`. Un único acento de marca para acción, selección y foco; no hay segundo acento decorativo. La familia semántica de estado (`#6ee7b7` éxito, `#fde68a` aviso/error, `#93c5fd` información, `#cbd5e1` neutro) solo comunica estado: texto, punto, borde de 1 px de su propio aviso, insignia con fondo teñido al 18 % o relleno sólido de un control de estado con texto `#07131e`; nunca fondo de página, sección o tarjeta ni adorno, ni borde lateral. Contraste mínimo 4,5:1 en texto y 3:1 en borde de control, foco e indicador, medido sobre el fondo real. Hover, foco y deshabilitado se resuelven con los mismos tokens cambiando tono o borde. El detalle de componentes y pantallas vive en `DESIGN.md`.

- La tipografía y la forma siguen la capa de identidad de las webs: Avenir para el texto, cuerpo de 15 px con interlineado 1.8 sobre fondo oscuro, etiquetas de 11 px en caja alta con interletra y titulares con interletra negativa. Tarjetas, formularios, campos y botones van sin radio; el radio queda para etiquetas, píldoras y círculos. La escala tipográfica añade `--text-meta: 13px`, `--text-field: 16px`, títulos de 20/24 px y página `clamp(28px, 6vw, 36px)`.
- El pie web es el de la capa de identidad, copiada en `src/Comicteca.Web/wwwroot/identidad/` desde el paquete `2.3.0` y comprobada por huellas (`SHA256SUMS`) en el CI: marca, «Volver arriba» y copyright, sin enlace al repositorio ni a la licencia, y declara que es una aplicación personal. No afirma que los datos sean de demostración: el conjunto inventado es el del repositorio, no el de la instancia local. Android no tiene pie (`PieApp` se retiró).
- Mobile-first: una columna en el móvil; la rejilla crece sola hasta tres columnas en escritorio.
- Un icono propio para la instalación y el lanzador; la pestaña usa la baldosa de la identidad. Ninguna imagen decorativa más. La tipografía es Avenir y la pila del sistema; no se descargan fuentes.
- Todo control tiene un borde de 3:1 como mínimo y foco visible (contorno de 2 px en `--accent` con 4 px de separación sin transición); el objetivo táctil mide 44 px y ningún texto informativo baja de 11 px. El halo radial de acento se reserva a la entrada de sesión y, como máximo, uno por vista.
- No se edita a mano `src/Comicteca.Web/wwwroot/identidad/*`: se sincroniza desde el paquete verificado y se regeneran `SHA256SUMS`; el CI comprueba las huellas.

## Verificación

```bash
export GH_PACKAGES_TOKEN="<pat-de-solo-lectura>"
dotnet restore Comicteca.slnx
dotnet build Comicteca.slnx -c Release -warnaserror
dotnet test Comicteca.slnx -c Release --no-build
dotnet format Comicteca.slnx --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

El CI añade la cobertura del contrato compartido —umbral del 80 % de línea sobre `Comicteca.Client`, sin el contexto generado—, la comprobación de enlaces de la documentación, la comprobación de que la web publicada solo lleva el registro público con `scripts/comprobar-web-publicada.sh`, la autoprueba de `scripts/medir-rendimiento.py`, el escaneo de secretos con las acciones de `lanuzalorenzo/core`, el análisis estático con CodeQL, el escaneo de las imágenes con Trivy —los escaneos publican SARIF—, `.github/workflows/codeql-gate.yml` vigila cada mañana y tras cada CI de `main` las alertas abiertas de code scanning y las convierte en un issue, que cierra solo cuando no queda ninguna, y el trabajo «Interfaz en navegador (375 px)» arranca la API y la web con una clave de prueba y ejecuta `tests/e2e` con Chromium. El procedimiento completo está en `docs/pruebas.md`.

El cliente Android queda fuera de esa solución y se verifica en `.github/workflows/android.yml`: `dotnet test` de `tests/Comicteca.App.Tests` con umbral del 70 % de línea en Core, auditoría de paquetes vulnerables, SBOM CycloneDX y compilación Release del APK con una clave efímera. El APK no se publica como artefacto del run —en un repositorio público lo descargaría cualquiera—: se comprueba que existe y se descarta. La prueba e2e en emulador vive en `.github/workflows/android-e2e.yml`, fuera de los checks de PR, y se lanza a mano o cada noche.

Ejecución local: la web necesita la API en marcha con `Autenticacion__TokenLocal` definida. Sin esa clave la API no arranca (ADR 0006). Para desarrollo, `dotnet run --project src/Comicteca.Api` (puerto 5094) y `dotnet run --project src/Comicteca.Web` (puerto 5077), con la clave en el entorno; la web lee la dirección de la API de `src/Comicteca.Web/wwwroot/appsettings.json`. La pila completa en Docker local: copiar `.env.example` a `.env`, generar `COMICTECA_CLAVE` con `openssl rand -base64 48`, colocar el CSV en la ruta de `COMICTECA_CSV` (ignorada por Git) y ejecutar `docker compose up -d --build`, con la base en el volumen `comicteca_datos` (nombre de Compose: `comicteca_datos`); `GH_PACKAGES_TOKEN` se pasa como secreto de BuildKit para restaurar `LL.*`. La web queda en `http://localhost:5077` y la API en `http://localhost:5094`, alcanzable en la red de casa para Android. El detalle de copia y restauración está en [`docs/pruebas.md`](docs/pruebas.md).

## Estados

`Validado · Parcial · Runbook preparado · Diseño · Pendiente`.

### Migración a Docker local y retirada de recursos de Azure (lotes del 27 y 28 de diciembre de 2026)

- **Pila local: Validado.** Un solo `compose.yaml` con API y web (nginx con proxy de `/api/` y `/health`), base SQLite en el volumen `comicteca_datos`, CSV real montado en solo lectura fuera de Git y clave local obligatoria. La siembra desde el CSV montado, `/health`, el login web y `/api/mi-coleccion` se comprobaron sobre la pila local; las cabeceras se validaron contra nginx. La copia y la restauración se probaron en un volumen limpio. La colección real está cargada sin publicar nombres ni cifras.
- **Autenticación local: Validado en local.** `Autenticacion:TokenLocal` es la única clave; la API no arranca sin ella, compara SHA-256 en tiempo constante y emite la cuenta fija `propietario`; `/health` es anónimo. La web guarda la clave en `localStorage` como `comicteca.clave` y Android en SecureStorage; cerrar sesión las borra. La e2e web cubre clave incorrecta, clave correcta, persistencia y cierre; la e2e Android está adaptada a la clave local y pendiente de repetir en emulador.
- **Catálogo y cuenta: Validado en local con datos de demostración.** `AsociacionCuenta`, `RecuperacionDeColeccionHeredada`, reclamación de `cuenta-migrada`, `GET /api/mi-coleccion`, `GET /api/mi-coleccion/{obraId}?editorial=`, `PUT /api/cuenta/fichas/{id}/estado`, `GET /api/catalogo/por-codigo/{codigo}`, mantenimiento e importación del Catálogo, conciliación y cuarentena; las rutas antiguas de series, tomos y «Lo tengo» responden 404 con sesión. Las tablas heredadas `Series` y `Tomos` se conservan temporalmente para migración y conciliación. La conciliación sobre la colección real y la retirada física de las tablas heredadas siguen pendientes.
- **Web: Validado en local.** E2e en Chromium con sesión local, Catálogo, cuarentena, privacidad, diagnóstico y estados de cuenta; las comprobaciones de cabeceras se ejecutaron contra nginx de la pila local. Falta probar la cámara real en navegador.
- **Android: Parcial.** El núcleo compila y sus pruebas pasan en Linux; el APK Release se compiló con el rediseño anterior y la e2e se adaptó a la clave local en HTTP local, pendiente de repetir en emulador tras la migración. Faltan móvil físico, tableta y cámara real.
- **Copia y restauración: Validado en local.** `scripts/comicteca-copia` escribe una copia UTC `0600` en una carpeta `0700` fuera del repositorio; `scripts/comicteca-restaura` restaura con confirmación; `scripts/comicteca-probar-restauracion` restaura en un volumen limpio y compara integridad, recuentos y huellas SHA-256 por tabla.
- **Recursos de Azure: Validado.** El código, el CI y la documentación ya no los usan; el grupo de recursos de la fase 2 y el presupuesto de suscripción se borraron y comprobaron el 28 de diciembre de 2026, sin restos de Comicteca en la suscripción. El registro de la retirada está en [`docs/migracion-local.md`](docs/migracion-local.md) y el ADR 0022. No quedan despliegues, workflows de publicación ni IaC en el repositorio.
- **Siguientes fases:** novedades **Diseño** (fase 4); varias cuentas **Diseño** (fase 5), aunque `CuentaId` se guarda desde ya.

Los ADR de `docs/adr/` usan como estado de decisión `Propuesta`, `Aceptada` o `Sustituida` (total o en parte), no uno de los cinco estados del artefacto; llevan fecha en la cabecera, que es la del día en que se decidieron.

## Línea base

Los identificadores y el criterio son los de [`shared-dotnet/docs/linea-base.md`](https://github.com/lanuzalorenzo/shared-dotnet/blob/main/docs/linea-base.md). Esta sección traduce a los cinco estados lo que documentan [`docs/capacidades.md`](docs/capacidades.md) y el pipeline; no añade controles fuera de su alcance.

| Id | Estado | Evidencia |
|---|---|---|
| `auth` | Validado | `AutenticacionTests`: la API no arranca sin `Autenticacion:TokenLocal`; 401 sin clave o con clave incorrecta; 200 con la clave y cuenta fija `propietario`; `/health` anónimo; comparación SHA-256 en tiempo constante. La e2e web cubre el acceso con clave incorrecta y correcta el 27 de diciembre de 2026. |
| `permisos` | Pendiente | sin `AddPermissionPolicies` ni `RequirePermission`: la API limita a una sola cuenta fija, no a un permiso por rol. |
| `cors` | Validado | `AddDenyByDefaultCors` y `UseCors` con denegación por defecto; un origen permitido recibe la cabecera y uno desconocido no; pruebas de contrato en local y CI. |
| `cabeceras` | Validado | `UseSecurityHeaders` en la API y `docker/cabeceras.conf` en la web; `tests/e2e/prueba-cabeceras.js` contra nginx de la pila local el 27 de diciembre de 2026 —`nosniff`, `SAMEORIGIN`, `no-referrer`, `Permissions-Policy` y CSP sin orígenes externos, nonce del importmap y Blazor a 375 px—. Falta probar el permiso real de cámara en navegador. |
| `csp` | Validado | CSP en la API, en la web y en `/_framework/`, con el nonce del importmap comprobado contra la cabecera; ajustada para el respaldo `@zxing/library` 0.21.3 empaquetado del lector, sin CDN; validada contra nginx local el 27 de diciembre de 2026. |
| `limite` | Validado | 120 peticiones por minuto: 120 respuestas y la 121 con 429 en local y CI; la prueba negativa de `X-Forwarded-For` se hizo en local y contenedor; el cuerpo máximo sube a 1 MB en `POST /api/conciliacion` y `POST /api/biblioteca/importacion`. |
| `problemdetails` | Validado | una excepción no controlada devuelve 500 con `application/problem+json`; prueba de contrato en local y CI. |
| `salud` | Validado | `/health` responde sin token y sin datos de la colección; prueba de contrato en local y CI; healthcheck de Compose. |
| `permisos-workflow` | Validado | `permissions:` explícito en cada workflow, sin `write-all`: `contents: read` en el CI, `security-events: write` solo en SAST e imágenes y `contents`/`pull-requests: write` solo en el auto-merge. |
| `secretos` | Validado | Gitleaks sobre el historial completo en cada push y PR; el hook local de cada clon es la barrera anterior al push. |
| `sast` | Validado | CodeQL `security-extended` con SARIF y `codeql-gate.yml`, que abre un issue con las alertas abiertas y lo cierra al volver a cero. |
| `sca` | Validado | Trivy sobre las dos imágenes, bloqueante en `CRITICAL,HIGH` con corrección, `npm audit --audit-level=high` y auditoría NuGet con `NU1901`–`NU1904` como errores. |
| `contenedor` | Validado | cada Dockerfile usa un usuario no privilegiado: `USER $APP_UID` en la API y `USER nginx` en la web; el CI comprueba que la web no corre como root con `id -u` y valida `nginx -t` sobre la imagen final. |
| `dependabot` | Validado | `.github/dependabot.yml` y `dependabot-auto-merge.yml`, que fusionan parche y menor con los checks en verde. |
| `main` | Validado | ruleset `main`: pull request obligatoria, checks con rama actualizada, historial lineal y fusión solo por squash. |
| `iac` | No aplica | no queda infraestructura como código: la pila es un `compose.yaml` local sin recursos en la nube. |

## Despliegue

Solo hay despliegue local: `docker compose up -d --build` en el equipo del propietario, con la web en `COMICTECA_WEB_PUERTO` (5077 por defecto) y la API en `COMICTECA_API_PUERTO` (5094 por defecto). La red de casa es el único alcance; no se publica en internet ni se abre a redes externas. La API se expone en LAN para que el cliente Android pueda alcanzarla; la web la consume por nginx en el mismo origen. La colección se actualiza sustituyendo el CSV montado y recreando la base vacía tras una copia verificada. La copia y restauración están en `scripts/comicteca-copia` y `scripts/comicteca-restaura`. La decisión está en el [ADR 0003](docs/adr/0003-hospedaje-de-la-api.md) y el registro de la migración en [`docs/migracion-local.md`](docs/migracion-local.md).

No hay workflows de publicación ni despliegue automático. `.github/workflows/ci.yml` solo compila, prueba, analiza y escanea; `.github/workflows/android.yml` compila el APK con clave efímera y lo descarta; `.github/workflows/android-e2e.yml` lanza la e2e de emulador a mano o cada noche.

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

El repositorio es público y el CI se comporta como tal. `.github/workflows/ci.yml` ejecuta estos trabajos en cada push y en cada PR:

- **Compilación y pruebas:** la acción `dotnet` de `lanuzalorenzo/core` restaura, compila en Release con los avisos como errores, verifica el formato y ejecuta `dotnet test`. Publica el `.trx` y declara `packages: read` para el feed `LL.*`. Comprueba la versión de plataforma y las huellas de la copia de identidad. Añade la cobertura del contrato compartido con umbral del 80 % de línea, la comprobación de que la web publicada solo lleva el registro público con `scripts/comprobar-web-publicada.sh` y la autoprueba de `scripts/medir-rendimiento.py`.
- **Documentación:** la acción `check-links` de `lanuzalorenzo/core` valida los enlaces relativos y las anclas.
- **Interfaz:** arranca la API y la web con una clave de prueba y una base temporal y ejecuta `tests/e2e` con Chromium a 375 px con sesión; declara `packages: read`.
- **Secretos:** la acción `gitleaks` de `lanuzalorenzo/core` escanea el historial completo.
- **Dependencias:** auditoría de paquetes NuGet directos y transitivos con `NuGetAudit` en modo `all`, que falla la restauración con `NU1901`–`NU1904` como errores; informe de paquetes desactualizados, que no bloquea; y dependencias npm de la prueba de interfaz con `npm audit --audit-level=high`, que falla con altas y críticas.
- **Análisis estático:** la acción `sast` de `lanuzalorenzo/core` ejecuta CodeQL con `security-extended` sobre C# y publica el SARIF.
- **Imágenes:** la acción `check-sshd-baseline` revisa los Dockerfiles, se construyen la API y la web y la acción `scan` pasa Trivy sobre cada imagen publicando su SARIF. Un paso comprueba con `id -u` que la web no arranca como root y otro valida `nginx -t`.

Dependabot agrupa cada lunes las actualizaciones de NuGet, npm y las acciones. El flujo automático fusiona las de parche y minor con los checks en verde; las major quedan para revisión. El registro `github-packages` de `dependabot.yml` usa el secreto de Dependabot `LL_PACKAGES_TOKEN`, un PAT con `read:packages`, para proponer también actualizaciones de `LL.*`.

La protección de `main` es la misma regla que en el resto de repositorios públicos: un ruleset `main` con pull request obligatoria, los checks del CI, rama actualizada, historial lineal y sin bypass, y la fusión solo por squash. El hook local de Gitleaks sigue siendo obligatorio en cada clon: protege antes del push, no después.

## Plataforma compartida

Las acciones de `lanuzalorenzo/core` y los paquetes `LL.*` de `shared-dotnet` se consumen por versión publicada y fijada; no se copia su código. La versión de .NET, las actualizaciones mayores y las dependencias directas y transitivas siguen la [política de plataforma](https://github.com/lanuzalorenzo/core/blob/main/docs/versiones-y-dependencias.md): LTS, mayores de la familia bloqueados y pin de transitivas en el centro.

Un control que falte se resuelve en la plataforma, no aquí: si es general y ya está validado en esta aplicación, sube al paquete o a la acción con su prueba, en genérico y sin datos ni referencias a este repositorio. Si depende de la aplicación, se queda, y el motivo va en el commit; el ADR es para una decisión estructural. Una versión nueva se adopta en su propio cambio, con el CI en verde y después de estar en verde en el banco de pruebas; no se usan rangos flotantes. El cuándo, la lista de sitios que se tocan y la evidencia que cierra el cambio están en el [ADR 0008](docs/adr/0008-politica-de-versiones.md).

## Decisiones abiertas

Estas las decide el propietario, no el agente:

- **Edición especial:** puede guardarse como otra ficha de la misma obra con el mismo número y una edición o formato distinto; el conjunto de demostración aún la trae como serie aparte y no se reescribe sin decisión al conciliar.
- **Tomo único:** se representa con una ficha sin número y, si no se conoce, sin edición ni formato.
- **Cambio de editorial:** la editorial vive en cada ficha, así que una obra de la misma colección puede tener fichas de editoriales distintas; «Mi colección» agrupa por obra y editorial y hoy las muestra en grupos separados. Se unifica cuando aparezca el caso.
- **Huecos:** se calculan al mostrar; no se guardan.
- **Colección real en local:** el CSV real se limpia fuera de Git y se carga en la pila local; el repositorio y el CI usan el conjunto inventado. No se publican cifras ni nombres; el pie declara que es una aplicación personal.
- **Género:** no está en el modelo ni en la exportación. Se decide si entra en la ficha del Catálogo con datos propios; hasta entonces el listado filtra por editorial y texto, no por género.
- **Catálogo y cuenta:** el [ADR 0020](docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) fija que el Catálogo es propio y que la cuenta solo asocia fichas existentes con `Tengo` y `Leido` independientes, sin alta libre ni «Lo tengo». `Serie` y `Tomo` se conservan temporalmente para migración y conciliación, con las rutas antiguas retiradas. Faltan conciliar la colección real, retirar físicamente las tablas antiguas, probar los clientes en móvil físico y tableta y probar la cámara real.
