# Cómo probar Comicteca en local

Esta guía reúne lo que hay que ejecutar antes de dar un cambio por bueno y cómo comprobar la aplicación a mano. Lo que está probado y lo que no se resume en [`capacidades.md`](capacidades.md); aquí está el procedimiento.

## Qué cubre cada prueba

| Nivel | Dónde | Qué comprueba | Cómo se lanza |
|---|---|---|---|
| Dominio | `tests/Comicteca.Tests/TomoTests.cs`, `BibliotecaTests.cs`, `CodigoEanTests.cs` y `AsociacionCuentaTests.cs` | Pruebas de invariantes de colección, obra, ficha y código EAN, con paridad de aceptación y rechazo entre dominio y contrato; `Tomo` exige ficha de Biblioteca y no copia número ni edición; `Tomo` y `FichaBiblioteca` no exponen setters públicos de catálogo; título obligatorio, longitudes máximas y alta de tomo con ficha en la serie (modelo heredado). `AsociacionCuentaTests` añade 7 casos del modelo nuevo: `Tengo` y `Leido` independientes, rechazo de `false/false`, `CambiarCuenta` conserva el estado y la reclamación de las filas de migración | `dotnet test` |
| API y asociaciones de cuenta | `tests/Comicteca.Tests/MiColeccionApiTests.cs`, `AsociacionCuentaTests.cs` y `ControlesCompartidosTests.cs` | Pruebas de contrato con base SQLite temporal: `GET /api/mi-coleccion` paginado y filtrado por texto y editorial, con normalización de página y tamaño y totales globales; `GET /api/mi-coleccion/{obraId}?editorial=` con 200, 400 si falta `editorial` y 404 si no hay fichas; `PUT /api/cuenta/fichas/{id}/estado` con las cuatro combinaciones de `Tengo`/`Leído`, 404 de ficha inexistente, 400 por campos extra o ausentes, borrado con `false/false` y 200 vacío; `GET /api/catalogo/por-codigo/{codigo}` con 200, 400 y 404; las rutas retiradas de series, tomos, búsqueda antigua y «Lo tengo» responden 404 con sesión; la migración y reclamación de asociaciones; más CORS, cabeceras, 413, 429, `X-Forwarded-For` sin cuota nueva, excepción no controlada con ProblemDetails y `/health` | `dotnet test` |
| Alta y baja de tomos en Application (heredado) | `tests/Comicteca.Tests/AltaTomoApplicationTests.cs` | 7 pruebas con SQLite temporal de la lógica interna que se conserva para migración y conciliación: ficha vacía lanza argumento, ficha o serie inexistente devuelve no encontrado, alta enlaza la ficha y deriva código y catálogo, segunda referencia duplicada, EAN derivado repetido, borrar tomo o serie conserva la ficha. No está expuesta en la API | `dotnet test` |
| Catálogo por código y estados de cuenta | `tests/Comicteca.Tests/MiColeccionApiTests.cs` y `AsociacionCuentaTests.cs` | Pruebas de contrato con SQLite temporal para `GET /api/catalogo/por-codigo/{codigo}`: normalización de guiones e ISBN-10 con `x` minúscula, 400 con el motivo en `errors.codigo` para formato y dígito de control, 404 para EAN válido ausente del Catálogo, 200 con la ficha y los estados de la cuenta y 401 sin token; el guardado de estados valida el cuerpo, rechaza campos extra y nunca escribe si `false/false` no tenía asociación | `dotnet test` |
| Lectura de Biblioteca | `tests/Comicteca.Tests/BibliotecaApiTests.cs` | 14 pruebas de contrato con SQLite temporal y datos sintéticos propios: ficha por identificador 200/404, búsqueda por EAN/ISBN normalizado con 200, 400 con motivo y 404, código existente con filtro combinado sin resultados que devuelve 200 vacío, búsqueda por título, colección, editorial y número sin distinguir mayúsculas, paginación y límites como el listado, parámetros inválidos y 401 sin token | `dotnet test` |
| Invariantes de lectura de Biblioteca | `tests/Comicteca.Tests/BibliotecaConsultaTests.cs` | 11 pruebas: los DTOs de lectura son sellados, sin setters mutables ni tipos del dominio, con los campos JSON previstos; `IBibliotecaReader` solo declara lecturas; `EfBibliotecaReader` no deja entidades en el `ChangeTracker` y comprueba existencia por código; `ConsultaDeBiblioteca.Crear` rechaza números no positivos y códigos no normalizados o inválidos | `dotnet test` |
| Contrato de Mi colección y estados | `tests/Comicteca.Tests/ContratoDelListadoTests.cs` y `ContratoDelTomoPorCodigoTests.cs` | 4 pruebas: las páginas de Mi colección, la obra y la ficha con estado que serializa el servidor se deserializan con el contrato JSON del cliente; el estado de cuenta usa camel case y acepta `Leido` sin `Tengo` | `dotnet test` |
| Conexión única en lecturas | `tests/Comicteca.Tests/LecturaEnUnaConexionTests.cs` y `PresupuestoDeConexiones.cs` | 4 pruebas con SQLite y `Pooling=False`: un contador de conexiones y comandos comprueba que el listado, el detalle, la búsqueda por código y la búsqueda de Biblioteca —incluidos el código inexistente y el código existente con filtro vacío— abren y cierran una sola conexión con varias consultas; las lecturas de una sola consulta (`ObtenerAsync` con ficha encontrada y ausente, cuarentena y auditoría) abren y cierran una conexión y ejecutan un solo comando; también comprueba el cierre ante fallo y cancelación de la lectura | `dotnet test` |
| Presupuesto de transacciones | `tests/Comicteca.Tests/TransaccionesEnUnaConexionTests.cs` y `PresupuestoDeConexiones.cs` | 5 pruebas con SQLite y `Pooling=False`: importación CSV, alta, edición, baja, conciliación y alta de tomo desde ficha abren una conexión, inician una transacción explícita y la confirman; los rechazos y conflictos —importación duplicada, EAN duplicado, ficha inexistente o en uso, tomo desde ficha inexistente o ya enlazada— la revierten sin abrir otra conexión; CSV mal formado y conciliación inválida validan antes sin conexión ni transacción; un fallo de base por trigger revierte la importación y no deja filas; la recuperación de tomos heredados confirma la transacción con una conexión y sin pendientes revierte. Deja fuera los cuatro métodos de `EfSerieWriter` sin transacción explícita | `dotnet test` |
| Recuperación de tomos heredados | `tests/Comicteca.Tests/RecuperacionColeccionHeredadaTests.cs` | 8 pruebas SQLite: convierte los `Tomos` heredados sin ficha en fichas y asociaciones `cuenta-migrada`, es idempotente y no recrea asociaciones borradas, reutiliza fichas por EAN o clave natural única sin emparejar al azar si es ambigua, elimina duplicados sin enlace, normaliza números inválidos, omite filas inconsistentes sin tumbar el arranque y transfiere el código de un duplicado a la ficha existente | `dotnet test` |
| Rendimiento y humo | `scripts/medir-rendimiento.py` y `scripts/humo-api-publicada.sh` | Autopruebas locales contra un servidor HTTP falso: el banco valida páginas distintas, token, calentamiento, peticiones fijas y rechazo de token incorrecto; el humo valida salud, umbral superado, cuerpo no sano y 401 en ruta protegida | `python3 scripts/medir-rendimiento.py --autoprueba`; `./scripts/humo-api-publicada.sh --autoprueba` |
| Dependencias de red | `tests/Comicteca.Tests/DependenciasDeRedTests.cs` | 6 pruebas: el `Comicteca.Api.deps.json` compilado no contiene `Microsoft.Extensions.Http.Resilience` ni `Polly`; `Microsoft.Extensions.Http.Resilience` es privado en `Client`; Web y `App.Core` lo declaran; la API referencia `Client`; `Application` solo referencia `Domain` y no declara paquetes | `dotnet test` |
| Esquema de Biblioteca y asociaciones | `tests/Comicteca.Tests/EsquemaBibliotecaTests.cs` | 16 pruebas: migración SQLite con tablas e índices de Biblioteca, `FichaBibliotecaId` nullable con FK, filas heredadas conservadas en `Tomos` y `Cuarentena` vacía con `Codigo` nullable, índice único normalizado; migración `AsociacionesCuenta` con índice único `(CuentaId, FichaBibliotecaId)`, FK con borrado restringido y backfill de cada `Tomo` enlazado a `Tengo = 1` y `Leido = 0`; migración `ProcedenciaExternas` con tablas e índices de fuentes, mapeos, correcciones, ejecuciones y conflictos y claves ajenas; ausencia de cambios pendientes del modelo en SQLite y SQL Server y script de SQL Server con `NEWID()` y sin migraciones destructivas | `dotnet test` |
| Procedencia y fuentes (dominio) | `tests/Comicteca.Tests/ProcedenciaTests.cs` | 9 pruebas: normalización de alias y estados de `FuenteCatalogo`, URL, fecha y huella de `MapeoExterno` con marca de obsoleto, campos y limpieza de `CorreccionLocal`, recuentos y fallo de `EjecucionSincronizacion`, propuesta, candidatos y resolución de `ConflictoSincronizacion`, traducción de acciones y estados, huella estable y sensible a los campos, y configuración en memoria con alias normalizado y campos por defecto | `dotnet test` |
| Descargador HTTP y adaptadores de fuentes | `tests/Comicteca.Tests/AdaptersFuenteTests.cs` | 15 pruebas: configuración desde API con alias, formato, URL y campos; `api-json` con ruta, campos y URL relativa; `feed-json` con lista raíz, máximo y omisión de no objetos; rechazo de respuestas inválidas y URL de fuente inválida sin exponer el cuerpo; `sitemap-producto` con JSON-LD Product filtrado por patrón y omisión de páginas sin producto; `calendario-html`; `HttpDescargadorFuente` con manejador HTTP falso para `http`/`https`, sin redirecciones ni cookies, `robots.txt` acotado, ritmo por host, tamaño máximo, token solo al mismo host y errores sin URL, token ni cuerpo | `dotnet test` |
| Sincronización transaccional y conflictos | `tests/Comicteca.Tests/SincronizacionSqliteTests.cs` | 19 pruebas con SQLite temporal: descarga y análisis fuera de la transacción; aplicación por fuente entera en transacción con rollback ante fallo; emparejamiento por mapeo externo, EAN/ISBN o candidatos por editorial, colección, número y título; propuesta de cambio de edición o código y override local como conflicto sin sobrescribir; marcado de mapeos obsoletos; conservación de asociaciones y correcciones locales; resolución `aplicar`, `descartar`, `vincular` y `crear`; cierre de un posible duplicado pendiente cuando la siguiente sincronización encuentra un único candidato; rechazo de `vincular` fuera de un posible duplicado; retirada de mapeos y rechazo con 409 si el conflicto ya está resuelto o choca | `dotnet test` |
| API de fuentes, conflictos y procedencia | `tests/Comicteca.Tests/FuentesApiTests.cs` y `ContratoDeFuentesTests.cs` | 7 pruebas de contrato con SQLite temporal y descargador falso en memoria: 401 sin token en las siete rutas; `GET /api/fuentes` sin exponer la URL de configuración, token ni selectores; `POST /api/fuentes/sincronizar` por alias o activas, 400 en `errors.fuentes` sin fuentes activas y 404 de alias desconocido; `GET /api/fuentes/ejecuciones`; `GET /api/fuentes/conflictos` por estado con 400 en `errors.estado`; `POST /api/fuentes/conflictos/{id}/resolver` con `accion` y `fichaId`, campos extra rechazados en `errors.campos`, 404 y 409; `DELETE /api/fuentes/mapeos/{id}` 204/404 y `GET /api/biblioteca/fichas/{id}/procedencia`; 3 pruebas de contrato servidor-cliente que leen las respuestas con `Comicteca.Client` | `dotnet test` |
| Importación de Biblioteca: validación | `tests/Comicteca.Tests/ImportacionBibliotecaValidacionTests.cs` | 29 casos: formato, campos obligatorios, longitudes, número positivo y código EAN-13 con fila, campo y motivo; duplicados en lote y contra la base; planificación de colección, obra y ficha nuevas o reutilizadas; corrección por EAN o por clave natural; plan de poda de obras y colecciones huérfanas cuando la corrección cambia de título o de colección, y conservación de la colección cuando solo cambia el título; separación respecto del alta de la colección | `dotnet test` |
| Importación de Biblioteca: SQLite | `tests/Comicteca.Tests/ImportacionBibliotecaSqliteTests.cs` | 13 pruebas con SQLite temporal: importación de CSV y de filas, creación y corrección sin duplicar, actualización del tomo enlazado, poda real de la obra y la colección antiguas al corregir el EAN, rechazo atómico ante duplicados, campos ausentes, número incoherente, fallo de base o CSV mal formado, y comprobación de que el mantenimiento no es accesible desde el alta de la colección | `dotnet test` |
| Mantenimiento de Biblioteca por API | `tests/Comicteca.Tests/MantenimientoBibliotecaApiTests.cs` | Pruebas de contrato con SQLite temporal, actualizadas al lote del 26 de diciembre de 2026: 401 sin token en mantenimiento; alta de ficha con normalización de ISBN-10 y 201 con `Location`; duplicado por EAN o clave natural con 409; validación con 400 y claves camelCase; edición que actualiza el código del tomo enlazado y detecta conflictos; al cambiar solo el título conserva la colección y crea una obra nueva; la baja elimina las asociaciones de la ficha y solo devuelve 409 si queda un `Tomo` heredado que la referencia; la antigua ruta `POST /api/biblioteca/fichas/{id}/coleccion` responde 404; importación por JSON y CSV crudo con creación, corrección y normalización; lote inválido con 400 `ValidationProblem` sin escribir nada y sin 409; más de 16 KB admitido hasta 1 MB y 413 por encima | `dotnet test` |
| Pantallas de Mi colección, Catálogo, búsqueda por código, lector y fuentes | `tests/Comicteca.Client.Tests`, `tests/Comicteca.App.Tests`, `tests/e2e` | En verde el 27 de diciembre de 2026: 71 pruebas del contrato compartido y 245 del núcleo Android; las 184 comprobaciones e2e web se ejecutaron en verde el 27 de diciembre de 2026, incluidas las nuevas de fuentes explicadas en `tests/e2e/prueba-web.js`, y las 25 comprobaciones de privacidad se ejecutaron en verde el 27 de diciembre de 2026; cubren búsqueda visible de entrada, escáner local con permiso solo al pulsar y caída a manual, toggles `Tengo`/`Leído` independientes, Catálogo como administración separada y, en el contrato y el núcleo Android, fuentes, ejecuciones, conflictos, resolución, mapeos y procedencia con equivalentes web y Android | `dotnet test` y `npm test` |
| Conciliación: validación y CSV | `tests/Comicteca.Tests/ConciliacionValidacionTests.cs` | 16 casos: validación de campos obligatorios, longitudes, número positivo y código EAN-13 con fila y campo; lectura del CSV de demostración de 65 filas y 20 series con coma en el título; quinta columna opcional `Codigo` y sus alias `CodigoEan` e `Isbn` con comillas, comillas escapadas y CRLF; errores de cabecera y fila; DTOs de conciliación y cuarentena de solo lectura, código EAN/ISBN expuesto en `FilaCuarentenaDto`, marca «sin conciliar» y puerto de cuarentena solo de lectura | `dotnet test` |
| Conciliación con SQLite | `tests/Comicteca.Tests/ConciliacionSqliteTests.cs` | 7 pruebas con SQLite temporal: heredados enlazados por EAN/ISBN y por título, editorial y número en el mismo tomo; filas no resueltas o ambiguas en cuarentena sin contar como Biblioteca ni colección y conservando el código EAN/ISBN de heredados y CSV; deduplicación por código sin colapsar códigos distintos; una fila resuelta más tarde se retira de la cuarentena sin tocar las pendientes y repetir sigue siendo idempotente; series vacías eliminadas; CSV de demostración conciliado completo e idempotente; lote inválido sin cambios | `dotnet test` |
| Conciliación por API | `tests/Comicteca.Tests/ConciliacionApiTests.cs` | 9 pruebas de contrato con SQLite temporal: 401 sin token en conciliación y cuarentena; CSV crudo con ISBN normalizado; JSON por título, editorial y número; cuerpo vacío que concilia heredados; JSON `null` y cuerpo vacío sin CSV; no resueltas en cuarentena marcadas «sin conciliar», sin crear colección ni Biblioteca; la cuarentena conserva y expone el código y retira la fila al resolverla más tarde sin duplicar al repetir; CSV de más de 16 KB aceptado hasta 1 MB y 413 por encima; errores 400 con el campo y sin escribir, incluido `csv` repetido y campos extra | `dotnet test` |
| Filtro Unicode | `tests/Comicteca.Tests/FiltroUnicodeTests.cs` | 1 prueba: en SQLite, el filtro pliega mayúsculas y tildes en texto y editorial igual que `ToLowerInvariant` | `dotnet test` |
| Compatibilidad de Mi colección | `tests/Comicteca.Tests/ContratoDelListadoTests.cs` | 2 pruebas: la página de Mi colección y el detalle de obra que serializa el DTO del servidor se deserializan con el contrato del cliente, conservando `ObraId`, editorial, recuentos y totales | `dotnet test` |
| Contrato de la cuarentena | `tests/Comicteca.Tests/ContratoDeLaCuarentenaTests.cs` | 1 prueba: la cuarentena que serializa el servidor se deserializa con el contrato del cliente conservando identificador, serie, editorial, número, edición, código y marca «sin conciliar», con y sin código | `dotnet test` |
| Seguimiento EF | `tests/Comicteca.Tests/ConsultaSinSeguimientoTests.cs` | 2 pruebas: una lectura deja el `ChangeTracker` vacío; un alta nueva y un tomo añadido a una serie existente dejan la entidad seguida y el cambio persistido (el tomo se vincula a una ficha de Biblioteca creada en la prueba) | `dotnet test` |
| Proveedor | `tests/Comicteca.Tests/ProveedorTests.cs` | 24 pruebas: proveedor, cadenas de servicio y de migraciones, credencial de servicio sin contraseña, cadena ilegible y opciones de Azure SQL | `dotnet test` |
| Configuración de despliegue | `tests/Comicteca.Tests/ConfiguracionDespliegueTests.cs` | 9 pruebas: reconoce los `compose`, `.env` y `appsettings` que se vigilan, no confunde otros nombres, y recorre los archivos versionados fallando si una cadena lleva contraseña | `dotnet test` |
| Telemetría | `tests/Comicteca.Tests/TelemetriaDeAzureTests.cs` | 3 pruebas: sin `APPLICATIONINSIGHTS_CONNECTION_STRING` no se registra el exportador, con cadena se registran trazas y métricas, y la variable de entorno gana a la clave anidada | `dotnet test` |
| Web publicada | `scripts/comprobar-web-publicada.sh`, `.github/workflows/ci.yml` | 7 comprobaciones con valores y 6 en la publicación vacía: los dos `appsettings` solo llevan claves del registro, ninguno nombra credenciales, los tres valores están y no vienen vacíos cuando la publicación los lleva, no se publicó el de desarrollo y `wwwroot` no trae llaves privadas por cabecera ni por extensión | `dotnet publish` y el script; en el CI, tras las dos publicaciones |
| Autenticación | `tests/Comicteca.Tests/AutenticacionTests.cs` | 23 pruebas: 13 de contrato con emisor de prueba —401 sin token, 200 con la cuenta permitida con clientes Web y Android, 403 con otra cuenta, sin `azp` y con otro cliente, 401 con otra clave, emisor, audiencia o vigencia, y `/health` anónimo— y 10 de arranque, que falla si falta `Authority`, `Audience` o `CuentaPermitida`, si sigue la clave antigua `ClientePermitido` o si la lista de clientes llega escalar, vacía o con entradas en blanco, y que arranca sin la lista opcional o con la lista Web y Android. No hay interruptor que la desactive | `dotnet test` |
| Interfaz | `tests/e2e/prueba-web.js` | 184 comprobaciones ejecutadas en verde el 27 de diciembre de 2026 en Chromium con sesión y un CSV sintético de 30 fichas (`tests/e2e/coleccion-e2e.csv`): la API rechaza la lectura sin token, sin sesión la web no llama a la API, la pantalla de configuración ausente y el fallo de arranque genérico con «Recargar», la entrada por el emisor de prueba, la portada «Mi colección» con búsqueda por EAN/ISBN y escáner visibles de entrada, toggles `Tengo`/`Leído` independientes en la ficha encontrada y en el detalle `/obra/{ObraId}?editorial=`, filtros por editorial y texto, paginado de 24 en 24 con `aria-busy`, bloqueo y «Actualizando» mientras espera y página anterior visible, rejilla de tres columnas a 1440 px, sin desbordamiento horizontal en 320, 375, 768, 1024 y 1440 px, la pantalla de obra, el Catálogo en `/biblioteca` con alta, edición, baja con confirmación, importación CSV válida e inválida, búsqueda por código y filtros independientes y sin «Lo tengo» ni alta libre, la cuarentena —carga retenida, vacío, error con reintento, fila «sin conciliar» con código y sin acciones—, los estados de cuenta y sus errores 404/400, la sesión que sobrevive a recargar, el cierre de sesión que vacía el almacenamiento y el permiso de cámara pedido solo al pulsar «Escanear» con entrada manual si se deniega | `npm test` con el emisor y la pila arrancados con `start.sh` |
| Aviso de privacidad | `tests/e2e/prueba-privacidad.js` | 15 llamadas a `check(` —25 comprobaciones ejecutadas en verde el 27 de diciembre de 2026, porque una llamada recorre las cuatro secciones, otra los cuatro textos y otra los cinco anchos— en Chromium: se abre desde la entrada sin sesión y desde el menú de la cuenta con sesión, comprueba `/privacidad`, las cuatro secciones y frases clave, el enlace al aviso privado de vulnerabilidades con `href` y `rel="noopener noreferrer"`, el enlace de vuelta a la colección, la ausencia de desbordamiento horizontal en 320, 375, 768, 1024 y 1440 px y que no hay errores de JavaScript | `npm test` con el emisor y la pila arrancados con `start.sh` |
| Cabeceras y CSP | `tests/e2e/prueba-cabeceras.js` | 36 comprobaciones en el ensayo local y 46 sobre HTTPS —las mismas más HSTS en tres respuestas, el 301 del HTTP y dos de `connect-src` que el perfil local no necesita—: cabeceras de seguridad y CSP en la web, en `/_framework/` y en la API, el nonce del importmap contra el de la cabecera, el 401 de la API sin token en la ruta protegida (`/api/mi-coleccion` desde el lote del 26 de diciembre) y Blazor arrancando a 375 px sin violaciones de CSP. La prueba usa `Permissions-Policy: camera=(self)` y la CSP del lector; contra el servidor de desarrollo local falla en `X-Content-Type-Options: nosniff` porque no aplica cabeceras nginx, y queda pendiente validarla contra contenedor o perfil de producción | `npm run test:cabeceras` con la pila en contenedores |
| Contenedores | `compose.yaml`, `compose.prod.yaml`, `compose.imagen.yaml` | Puertos, healthchecks, reinicio automático y volumen de la base; el perfil de producción añade TLS, el proxy de la API y el 301 del HTTP; el de la imagen arranca la publicada por digest, sin construir | Manual, con Docker |
| Análisis estático | `.github/workflows/ci.yml` | CodeQL con `security-extended` sobre C# y SARIF publicado | Trabajo «Análisis estático (CodeQL)» del CI |
| Infraestructura como código | `infra/main.bicep`, `infra/presupuesto.bicep`, `scripts/comprobar-nombres-iac.py` | `bicep build` sin avisos, nombres de recurso salidos de la función `nombre` —con autoprueba que rechaza un literal— y Trivy en modo `azure-arm` sobre el ARM compilado | El mismo trabajo de análisis estático del CI |
| Puerta de CodeQL | `.github/workflows/codeql-gate.yml` | Cada mañana y tras cada CI de `main` consulta las alertas abiertas de code scanning sobre `refs/heads/main`, abre o actualiza un issue con la tabla y lo cierra cuando vuelve a cero | Cron diario, disparo manual o el CI de `main` |
| Imágenes | `.github/workflows/ci.yml`, `src/Comicteca.Api/Dockerfile`, `src/Comicteca.Web/Dockerfile` | Baseline de sshd sobre musl, Trivy sobre las dos imágenes con SARIF, y `id -u` distinto de 0 en la web | Trabajo «Imágenes de contenedor (Trivy)» del CI |
| Static Web Apps | `src/Comicteca.Web/wwwroot/staticwebapp.config.json`, `scripts/preparar-swa.py`, `scripts/comprobar-swa.sh`, `.github/workflows/swa.yml` | La autoprueba del preparador en el CI inyecta el origen de la API, los hashes de los scripts en línea y `ApiBaseUrl`; el workflow publica de forma automática en cada fusión a `main`; `comprobar-swa.sh` mide cabeceras, CSP y fallback sobre la dirección | `preparar-swa.py --autoprueba` en el CI; automático en la fusión; `workflow_dispatch` a mano para otra URL; `comprobar-swa.sh <url>` a mano |
| Móvil real | — | Safari, lector de pantalla y dispositivo físico | Manual, pendiente |
| Cliente Android | `tests/Comicteca.App.Tests` | 245 pruebas del núcleo Android y de las piezas compartidas que consume, en verde el 27 de diciembre de 2026, con xUnit y coverlet: validación, DTOs de Mi colección y estados de cuenta, listado paginado con filtros y `Actualizando`, ViewModels `InicioViewModel` (Mi colección, búsqueda por código y estados `Tengo`/`Leído`), `ObraViewModel` (ficha con toggles independientes), `BibliotecaViewModel` (Catálogo con alta, edición, baja e importación CSV, sin alta desde ficha ni «Lo tengo», y fuentes, ejecuciones, conflictos, resolución, mapeos y procedencia), cuarentena de solo lectura, búsqueda por código, lector con escáner falso y caída a manual, sesión, almacén, redacción de logs, configuración, salud, cliente HTTP contra un servidor falso y resiliencia (un `POST` no se reintenta ante fallo de red, un `GET` con 5xx se intenta tres veces y diez cancelaciones y diez 404 no abren el cortocircuito); la cobertura se midió por última vez el 25 de diciembre de 2026 en 85,43 % de línea con 219 pruebas (umbral 70 %), sin remedir en el lote del 27 | `dotnet test tests/Comicteca.App.Tests/Comicteca.App.Tests.csproj`; el procedimiento completo, en [`android.md`](android.md) |
| E2E Android | `tests/e2e/android/` | 84 comprobaciones en verde el 27 de diciembre de 2026 en el emulador API 35 contra el emisor OIDC de prueba: menú superpuesto de la cuenta, «Mi colección», detalle de obra con toggles independientes, Catálogo sin «Lo tengo» ni alta libre, filtros y fuentes plegables, paginación, Privacidad, cuarentena y cierre de sesión; lee el árbol de accesibilidad porque la actividad lleva `FLAG_SECURE`, instala una CA efímera en el almacén del emulador y usa HTTPS con `adb reverse`. La pasada histórica del 22 de diciembre tenía 54 comprobaciones del flujo anterior | `bash tests/e2e/android/run.sh` con el emulador arrancado; job `e2e` de `.github/workflows/android-e2e.yml` (manual y nocturno, pendiente de su primera ejecución en GitHub) |
| Contrato compartido | `tests/Comicteca.Client.Tests` | 71 pruebas en verde el 27 de diciembre de 2026 de `Formato`, `Listado`, `Validacion`, `MiColeccion`, `Biblioteca`, `Cuarentena`, `Fuentes`, los errores de ProblemDetails y el reintento de lectura —que usa la política de `Microsoft.Extensions.Http.Resilience` común con el cliente Android—; incluyen la normalización de EAN/ISBN, el rechazo por formato o dígito de control, las rutas nuevas de Mi colección, Catálogo, estados de cuenta y fuentes, la marca «sin conciliar» y los mensajes de cuarentena y fuentes. La cobertura medida en local el 25 de diciembre de 2026 fue 86,86 % de línea de `Comicteca.Client` sin el código generado, con 69 pruebas y umbral del 80 % en el CI; no se ha remedido en el lote del 27 | `dotnet test` y el paso «Cobertura del contrato compartido» del CI |

Las de dominio, API, autenticación y proveedor van en el trabajo de compilación y pruebas; la de interfaz, en su propio trabajo del CI. El ensayo con contenedores y la prueba manual no están automatizados.

### Static Web Apps

La web se publica de forma automática con el workflow `SWA` en cada fusión a `main`; a mano, `workflow_dispatch` permite indicar otra URL de API. Antes de desplegar, `scripts/preparar-swa.py` sustituye `__API_ORIGIN__` y `__SCRIPT_HASHES__` en el `staticwebapp.config.json` publicado y fija `ApiBaseUrl` en los dos `appsettings`; si queda un marcador o el origen no es https, falla. El workflow toma el origen de la API de `inputs.api_url` o de la variable `SWA_API_URL`, y exige las variables `AUTENTICACION_*` y el secreto `AZURE_STATIC_WEB_APPS_API_TOKEN` en el entorno `swa`; el entorno solo admite despliegues desde `main`. El origen de SWA ya está en `Cors__AllowedOrigins__0` de la API en `infra/main.bicep`. Después, `scripts/comprobar-swa.sh <url> --api-origin <api>` mide cabeceras, CSP y fallback; el listado y el alta con sesión se prueban a mano.

Para probarlo sin desplegar: publica la web, ejecuta `preparar-swa.py` sobre el artefacto y sirve `publicado/wwwroot` con `npx --yes --ignore-scripts @azure/static-web-apps-cli@2.1.0 start publicado/wwwroot`; `comprobar-swa.sh http://localhost:4280 --api-origin https://api.example.test` mide las mismas 19 comprobaciones contra el emulador. El 26 de noviembre de 2026 pasaron las 19.

## Requisitos

- .NET 10 SDK.
- Un `GH_PACKAGES_TOKEN` con permiso para leer GitHub Packages (`read:packages`), porque los paquetes `LL.*` viven en ese feed. No uses `GITHUB_TOKEN`: `gh` y Git la leen como credencial de la sesión.
- Docker con Compose, solo para el ensayo en contenedores.
- `mkcert` en el `PATH`, solo para el perfil de producción con HTTPS.
- Node 22, solo para la prueba de interfaz.
- Python 3, para `scripts/comprobar-swa.sh` y `scripts/comprobar-nombres-iac.py`.

## 1. La suite automática

```bash
export GH_PACKAGES_TOKEN="<pat-read:packages>"
dotnet restore Comicteca.slnx
dotnet build Comicteca.slnx -c Release -warnaserror
dotnet test Comicteca.slnx -c Release --no-build
dotnet format Comicteca.slnx --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

Resultado esperado: compilación sin avisos, **458 pruebas .NET correctas** en la pasada del 27 de diciembre de 2026 (387 de la API y el dominio, 71 del contrato compartido), **245 en el núcleo Android** en verde, formato sin cambios y ningún secreto. Las **184 comprobaciones e2e web** se ejecutaron en verde el 27 de diciembre de 2026 tras añadir la UI de fuentes y conflictos, y las **25 comprobaciones de privacidad** se ejecutaron en verde el 27 de diciembre de 2026. El APK del modelo nuevo se compiló y la e2e Android se ejecutó en el emulador API 35 con **84 comprobaciones en verde** el 27 de diciembre de 2026. La cobertura de `Comicteca.Client` y `Comicteca.App.Core` no se ha remedido en este lote: la última medición local del 25 de diciembre de 2026 dio 86,86 % y 85,43 % (umbrales 80 % y 70 %), con el código generado de los eventos de registro excluido. `prueba-cabeceras.js` no se ha podido validar contra el servidor de desarrollo y queda pendiente contra nginx/contenedor. Son las mismas comprobaciones del CI, que además ejecuta la prueba de interfaz, revisa los enlaces de la documentación, publica la web dos veces para comprobar con `scripts/comprobar-web-publicada.sh` que lo servido solo lleva el registro de sesión, ejecuta la autoprueba del preparador de Static Web Apps sobre la publicación con valores, ejecuta las autopruebas de `scripts/medir-rendimiento.py` y `scripts/humo-api-publicada.sh` y, en sus propios trabajos, pasa CodeQL al código y Trivy a las imágenes publicando el SARIF. El run 43246451547 (12 de noviembre de 2026) pasó los siete trabajos, incluidos CodeQL y las dos imágenes con su SARIF; antes, el 42248091775 (6 de noviembre de 2026) pasó los cinco de entonces con las 41 pruebas: compilación, enlaces, interfaz a 375 px, Gitleaks y el informe de dependencias vulnerables. El run 45377655256 (24 de noviembre de 2026) pasó los siete trabajos con la compilación y el escaneo de la IaC además de lo anterior. El CI reutiliza las acciones `dotnet`, `check-links` y `gitleaks` de `lanuzalorenzo/core`; los trabajos que restauran paquetes declaran `packages: read`; `Directory.Build.props` fija `TreatWarningsAsErrors` para que la compilación sea estricta también en local.

La suite usa una base temporal y un CSV propio: no toca tu base local ni tus datos.

El CI añade una comprobación de enlaces relativos y anclas con la acción `check-links` de `lanuzalorenzo/core`. No está en la lista local porque depende de ese repositorio; si tocas la documentación, puedes ejecutar su script con la raíz del proyecto y omitiendo `src/Comicteca.Web/wwwroot` y `src/Comicteca.Web/obj`, que contienen rutas generadas al compilar y publicar la web.

## 2. Arrancar la aplicación

En dos terminales:

```bash
# Los valores del registro están en entra-id.md; sin ellos la API no arranca.
export Autenticacion__Authority="https://login.microsoftonline.com/<tenant>/v2.0"
export Autenticacion__Audience="<client-id-de-la-api>"
export Autenticacion__CuentaPermitida="<object id de la cuenta>"
dotnet run --project src/Comicteca.Api    # http://localhost:5094
dotnet run --project src/Comicteca.Web    # http://localhost:5077
```

La primera vez, la API crea la base, aplica las migraciones y carga `data/coleccion.csv`. La web lee la dirección de la API de `src/Comicteca.Web/wwwroot/appsettings.json` y la sesión de `wwwroot/appsettings.Development.json`, que Git ignora porque WebAssembly no lee variables de entorno.

Desde el 13 de noviembre de 2026 no hay forma de arrancar sin sesión (ADR 0006): si falta alguno de los tres valores, la API lanza una excepción con el nombre de la clave y la web muestra una pantalla que nombra la configuración que falta, en vez de quedarse en blanco. Para probar sin tenant, la sección 3 levanta un emisor OIDC de prueba con esos valores puestos.

Para usar otra base o otro CSV, sin tocar los archivos:

```bash
ConnectionStrings__Comicteca="Data Source=/tmp/comicteca-pruebas.db" \
Datos__RutaCsv="$PWD/data/coleccion.csv" \
dotnet run --project src/Comicteca.Api
```

Abre siempre la web por `http://localhost:5077`. El CORS de la API permite ese origen; `http://127.0.0.1:5077` no está en la lista y la lista no cargará.

Para probar la sincronización de fuentes en local sin versionar nada, define las fuentes en `appsettings.Local.json` (ignorado por Git) o en variables de entorno con la misma forma, usando siempre un alias genérico y la URL que corresponda fuera del repositorio; los campos admitidos son `Alias`, `Formato` (`api-json`, `feed-json`, `sitemap-producto` o `calendario-html`), `Url`, `Activa`, `EditorialPorDefecto`, `ColeccionPorDefecto`, `Token`, `RitmoMs`, `MaximoBytes`, `RutaElementos`, `Patron`, `PatronUrl`, `MaximoElementos` y `Campos`. Las pruebas automáticas usan fixtures sintéticos y un `IDescargadorFuente` falso, sin salir a la red.

## 3. Prueba de interfaz

La prueba no puede correr sin sesión: la autenticación ya no se apaga. Autentica contra un emisor OIDC de prueba que vive en `tests/e2e` y solo existe aquí —HTTPS con un certificado efímero, firma RSA, JWKS y PKCE— y la API confía en ese certificado únicamente durante la prueba. `start.sh` levanta el emisor, la API y la web en `Production`; la prueba sirve un `appsettings` interceptado que apunta al emisor, así que el repositorio no guarda valores.

```bash
cd tests/e2e
npm ci
npm audit --audit-level=high
npx playwright install chromium   # solo la primera vez
RUNNER_TEMP=/tmp bash start.sh &  # emisor, API y web; corta con kill al terminar
npm test
```

Si 5077, 5094 o 5095 están ocupados, `start.sh` y los guiones aceptan `COMICTECA_WEB_PORT`, `COMICTECA_API_PORT` y `COMICTECA_IDP_PORT`; se pasan los mismos valores al arrancar y a `npm test`. Los valores por defecto no cambian.

Qué hace: comprueba que la API responde 401 sin token, que sin sesión la web pide entrar y no llama a la API, y que al entrar por el emisor de prueba aparece el nombre de la cuenta; comprueba que no hay desbordamiento horizontal en 320, 375, 768, 1024 y 1440 px, que a 1440 la rejilla usa tres columnas y que el panel de filtros se abre y se pliega con su botón; intercepta una configuración con un emisor no local en `AuthoritiesConocidas`: el arranque falla, la web muestra la pantalla de error con una salida «Recargar» sin exponer el detalle y no desborda en los cinco anchos. En «Mi colección» comprueba la búsqueda por EAN/ISBN y el escáner visibles de entrada, filtra por texto y editorial, pagina de 24 en 24 con Siguiente y Anterior pidiendo la página al servidor, bloquea los botones y muestra «Actualizando» mientras conserva la página anterior, y limpia los filtros volviendo al estado inicial. Busca una ficha por código, abre su obra en `/obra/{ObraId}?editorial=` y marca y desmarca `Tengo` y `Leído` de forma independiente, incluidas las cuatro combinaciones y la desaparición de la fila con `false/false`; comprueba los errores 400 y 404 de la API de estado. Recorre el Catálogo en `/biblioteca`: consulta, ficha, alta, edición, baja con confirmación, importación inválida y válida con limpieza de filtros y ausencia de «Lo tengo» y de alta libre de series o tomos. Abre el diagnóstico desde el menú de la cuenta con sus seis filas, «Volver a medir» contra `/health`, sin datos de la colección y sin desbordamiento a 375 px. Abre la cuarentena desde el menú de la cuenta: verifica que la API rechaza `/api/cuarentena` sin token, la carga retenida, el estado vacío sin botones de escritura, el error con «Reintentar» y una fila inyectada con `POST /api/conciliacion` marcada «sin conciliar» con serie, editorial, número, edición y código, sin acciones por fila; compara los totales de `/api/mi-coleccion` y `/api/biblioteca/fichas` antes y después, y que sin sesión pide entrar sin mostrar filas. Antes de salir retiene el token de la API del almacenamiento y comprueba que responde 200; tras el cierre de sesión verifica que vuelve al inicio, que no queda ningún token en `localStorage` ni en `sessionStorage` y que nada de lo que quede obtiene un 200. La pasada del 27 de diciembre de 2026 sumó **184 comprobaciones en verde** en local, incluidas las comprobaciones nuevas de la explicación de fuentes, del estado sin fuentes activas y de la ausencia de cabeceras vacías. También comprueba que la sesión sobrevive a recargar la página; las pruebas que simulan o deniegan el permiso de cámara no sustituyen la comprobación en un navegador real. El CI añade esta auditoría y la prueba a la suite de .NET.

`prueba-privacidad.js` recorre el aviso de privacidad: lo abre desde el enlace de la entrada sin sesión y desde el menú de la cuenta con sesión, comprueba la ruta `/privacidad`, las cuatro secciones y frases clave del texto, el enlace al aviso privado de vulnerabilidades con `rel="noopener noreferrer"`, el enlace de vuelta a la colección, la ausencia de desbordamiento horizontal en 320, 375, 768, 1024 y 1440 px y que no hay errores de JavaScript.

Se puede apuntar a otra dirección con `COMICTECA_WEB` y `COMICTECA_API`, o solo cambiar los puertos con `COMICTECA_WEB_PORT`, `COMICTECA_API_PORT` y `COMICTECA_IDP_PORT`; la dirección de la API que consume la aplicación llega en el `appsettings` interceptado y la autoridad del emisor se ajusta al puerto elegido. Los valores del emisor —autoridad, audiencia, ámbito, cuenta y nombre— están en `tests/e2e/emisor.json`, que leen el emisor, `start.sh` y la prueba.

Si algo falla y la página llegó a abrirse, deja una captura en `tests/e2e/artifacts/fallo.png`. La serie de prueba se borra dentro de la propia prueba; si falla antes, queda en la base temporal de `$RUNNER_TEMP`, que se descarta. La captura puede mostrar la colección cargada: úsala con el conjunto de demostración o no la compartas. En el CI corre en el trabajo «Interfaz en navegador (375 px)», que arranca el emisor, la API con una base temporal, la web y Chromium.

### Prueba e2e de Android

La app Android se recorre en un emulador API 35 con el mismo emisor OIDC de prueba y una CA efímera instalada solo en el almacén de sistema del emulador. `run.sh` compila la API, levanta API y emisor sobre HTTPS, genera una configuración local de prueba, compila e instala el APK, conecta los puertos con `adb reverse` y ejecuta `prueba-android.js`, que lee la pantalla con `uiautomator` porque la actividad lleva `FLAG_SECURE`. No usa dependencias npm y no toca Entra ID ni el APK de distribución.

```bash
# Con el AVD comicteca arrancado y adb root disponible
RUNNER_TEMP=/tmp/opencode \
ADB="$HOME/Android/platform-tools/adb" \
AndroidSdkDirectory="$HOME/Android" \
JavaSdkDirectory="$HOME/.local/opt/jdk-21-download/jdk-21.0.13.1+2" \
bash tests/e2e/android/run.sh
```

La última pasada cerrada sumó **84 comprobaciones en verde** en el emulador API 35 el 27 de diciembre de 2026 sobre el APK del modelo nuevo y el rediseño, con menú superpuesto, «Mi colección», `ObraPage` con toggles independientes, Catálogo sin «Lo tengo», filtros y fuentes plegables, paginación, Privacidad, cuarentena y cierre de sesión. La pasada histórica del 22 de diciembre tenía 54 comprobaciones del flujo anterior. Sigue pendiente probar la cámara y el permiso en un móvil físico y la ejecución en tableta. Los detalles de la pila, la CA y el job `e2e` están en [`android.md`](android.md). El job vive en el workflow aparte `.github/workflows/android-e2e.yml` (manual y nocturno, no es check de PR) y está pendiente de su primera ejecución en GitHub.

## 4. Ensayo con contenedores

```bash
export GH_PACKAGES_TOKEN="<pat-read:packages>"
export AUTENTICACION_AUTHORITY="https://login.microsoftonline.com/<tenant>/v2.0"
# La audiencia es el client ID (GUID); la URI api:// va en el scope.
export AUTENTICACION_AUDIENCE="<client-id-de-la-api>"
export AUTENTICACION_CUENTA_PERMITIDA="<object id de la cuenta>"
# Los tres de la web: sin ellos no hay sesión en el navegador.
export AUTENTICACION_CLIENT_ID="<client id de Comicteca Web>"
export AUTENTICACION_API_SCOPE="api://comicteca-api/acceso"
scripts/comicteca-sesion
docker compose up -d --build
docker compose ps                 # api y web en healthy
curl http://localhost:5094/health
cd tests/e2e && npm run test:cabeceras
```

Compose no arranca sin las tres variables de la API: las declara con `${...:?}` para que se detenga con el nombre de la que falta, en vez de levantar una API abierta. La imagen de la web se construye sin valores de sesión, porque WebAssembly no lee variables de entorno ([ADR 0007](adr/0007-valores-de-sesion-en-el-despliegue.md)). `scripts/comicteca-sesion` escribe esos valores en `.sesion/appsettings.Production.json` —ignorado por Git— y Compose lo monta en solo lectura en `/usr/share/nginx/html/appsettings.Production.json`. Si el archivo no existe, `docker compose up` se detiene nombrando la ruta en vez de crear un directorio vacío; para apuntar a otro sitio, `SESION_WEB_ARCHIVO`. `prueba-cabeceras.js` no lo necesita: sirve su propia configuración interceptada. La pila de compose es para el ensayo, no para la prueba de interfaz: esta última usa el emisor de prueba de la sección 3.

`prueba-cabeceras.js` recorre la web, un recurso de `/_framework/` y la API,
comprueba `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`,
`Permissions-Policy` y `Content-Security-Policy`, compara el nonce del importmap
con el de la cabecera y abre la interfaz a 375 px para confirmar que Blazor
arranca bajo la CSP sin violaciones: no basta con que la cabecera nombre a
MSAL, con la CSP activa falta comprobar que el token se renueva en silencio. Falla si el
navegador registra una violación. Es la prueba que cierra B.2a; las CSP de la web viven en `docker/cabeceras.conf` (ensayo local) y en `docker/cabeceras.prod.conf` (perfil HTTPS), y la de la API se compone con `LL.Security`. El lote del 25 de diciembre cambia `Permissions-Policy` a `camera=(self)` y ajusta la CSP para la librería empaquetada del lector, sin CDN; la prueba de cabeceras se actualiza en el mismo lote, pero contra el servidor de desarrollo falla en `X-Content-Type-Options: nosniff` porque no aplica cabeceras nginx. Queda pendiente ejecutarla contra contenedor o perfil de producción y comprobar el permiso real de cámara en un navegador. Las pruebas con cámara simulada o denegada no acreditan cámara trasera, enfoque ni lectura real.

La CSP del ensayo local fija el origen de la API en `http://localhost:5094`. Si cambias
`ApiBaseUrl` en `src/Comicteca.Web/wwwroot/appsettings.json`, cambia también
`connect-src` en `docker/cabeceras.conf` o el navegador bloqueará las llamadas.
El perfil de producción no lleva ese origen: con proxy es el mismo origen y usa
`connect-src 'self'` en `docker/cabeceras.prod.conf`, donde no hay que tocar nada
al desplegar salvo el host y el puerto.

La web queda en `http://localhost:5077` y la API en `http://localhost:5094`, publicadas solo en loopback. La base vive en el volumen `comicteca_datos`. Compose añade `Cors__AllowedOrigins__0` con el origen de la web y exige `AUTENTICACION_AUTHORITY`, `AUTENTICACION_AUDIENCE` y `AUTENTICACION_CUENTA_PERMITIDA` en el entorno del host: sin ellas `docker compose up` se detiene con el nombre de la que falta. La imagen fija `Production` y ya no hay entorno donde la autenticación se apague.

El token de `gh auth token` solo vale si la sesión tiene el permiso `read:packages`. Si el restore falla con 403, añádelo con `gh auth refresh -s read:packages` o usa un token que ya lo tenga; el token se pasa como secreto de BuildKit y no queda en la imagen.

Resultado observado el 6 de noviembre de 2026 con ese permiso: `api` y `web` en `healthy`, `/health` responde `Healthy`, la web devuelve 200 y la ruta protegida (entonces `/api/series`, hoy `/api/mi-coleccion`) listaba 20 series. El 14 de noviembre de 2026, ya con la autenticación obligatoria, la pila volvió a arrancar: API `healthy`, `/health` en `Healthy`, `/api/mi-coleccion` con 401 y las 36 comprobaciones de cabeceras en verde contra el compose real. Con los valores del tenant en la imagen, la web del contenedor redirige al `authorize` del tenant correcto, con su `client_id`, la URI de vuelta y el ámbito. Falta completar el login y el alta con la cuenta real.

El 9 de noviembre de 2026, con la CSP puesta, `npm run test:cabeceras` pasó 34 comprobaciones: cabeceras en el HTML, en un recurso de `/_framework/` y en la API, y la lista cargando a 375 px sin violaciones de CSP. Desde el 13 de noviembre de 2026 tiene 36 comprobaciones y no inicia sesión —la CSP solo admite el tenant de Microsoft y abrirla a un emisor de prueba sería debilitarla—: comprueba el 401 de la API sin token, el nonce del importmap contra la cabecera y que Blazor arranca sin violaciones. Los datos con sesión real los cubre la prueba de interfaz, que corre sin CSP.

### Perfil de producción con HTTPS

`compose.prod.yaml` es un archivo aparte, no un override del anterior. Cambia la topología: nginx sirve HTTPS y hace de proxy de `/api` y `/health`, y la API deja de publicarse. Se levanta solo con `-f compose.prod.yaml`.

```bash
export PATH="$HOME/.local/bin:$PATH"   # mkcert instalado sin privilegios
scripts/comicteca-tls                   # certificado en .tls/, ignorado por Git
API_BASE_URL="https://comicteca.localhost:5443" scripts/comicteca-sesion
docker compose -f compose.prod.yaml up -d --build
docker compose -f compose.prod.yaml ps  # api y web en healthy
curl -sS -o /dev/null -w "%{http_code} -> %{redirect_url}\n" http://comicteca.localhost:5080/
cd tests/e2e && NODE_EXTRA_CA_CERTS="$PWD/../../.tls/ca.pem" \
  COMICTECA_WEB="https://comicteca.localhost:5443" \
  COMICTECA_WEB_HTTP="http://comicteca.localhost:5080" npm run test:cabeceras
```

- **Un solo origen.** El navegador solo habla con nginx: la CSP del perfil usa `connect-src 'self'` y no hace falta CORS. La API sigue exigiendo token y `ApiBaseUrl` llega por `appsettings.Production.json`, que `scripts/comicteca-sesion` escribe con `API_BASE_URL`.
- **`comicteca.localhost`, no `localhost`.** HSTS se aplica por host: lo aprendido para `localhost` alcanzaría a todos sus servicios, sea cual sea su puerto. El 5080 solo responde 301 al 5443.
- **Límite conocido del ensayo:** HSTS reescribe la URL conservando el puerto, así que quien lo tenga aprendido para este host pedirá `https://comicteca.localhost:5080`, donde no hay TLS. En un despliegue real el par es 80→443 y el caso no existe; aquí, además, Chromium no aplica HSTS a `*.localhost` —no está comprobado en otros navegadores—, y el 301 cubre el primer acceso y a los clientes que no aplican HSTS.
- **Certificado de desarrollo.** `mkcert` emite el par para ese nombre y `.tls/` se monta en solo lectura; nada de eso se versiona. La clave queda en 644 porque nginx corre como su propio usuario dentro del contenedor. Sin `mkcert -install`, el navegador pedirá confirmar el certificado; la prueba lo acepta con `NODE_EXTRA_CA_CERTS`.
- **IPv6.** `comicteca.localhost` resuelve a `::1` en esta máquina, así que los puertos se publican en `127.0.0.1` y en `[::1]`.
- **HSTS se queda en el borde.** `AddHeader` en nginx, no `UseHsts()` en la API: con TLS terminado delante, la API no debe redirigir. La extensión de transporte de `LL.Hosting` sigue sin adoptarse ([ADR 0004](adr/0004-controles-compartidos.md)).

- **El límite por IP pasa a ser un cubo compartido.** La API recibe todas las peticiones con la dirección del contenedor de nginx y no confía en `X-Forwarded-For`, así que las 120 peticiones por minuto cuentan para el navegador entero y no por origen. `site.prod.conf` reenvía la cabecera para cuando el paquete admita declarar el proxy; hoy no se consume. El ADR 0004 la dejaba abierta antes de desplegar; se desplegó sin declararla, así que sigue abierta como riesgo residual.

Resultado observado el 15 de noviembre de 2026: `api` y `web` en `healthy`; `/health` responde `Healthy` a través del proxy; `/api/series` (hoy `/api/mi-coleccion`) sin token responde 401; el 5080 devuelve 301 al 5443; y `npm run test:cabeceras` pasa **46 comprobaciones** sobre HTTPS —las 36 de siempre más HSTS en el documento, en `/_framework/` y en la API, el 301 del HTTP y su destino, y el par de `connect-src 'self'` y «sin 5094» que el perfil local no necesita—. La misma prueba contra el ensayo local sigue en 36.

Los límites también se comprueban a mano contra el contenedor:

```bash
python3 -c "print('{\"titulo\":\"' + 'a'*20000 + '\",\"editorial\":\"E\"}')" \
  | curl -s -o /dev/null -w "%{http_code}\n" -X POST http://localhost:5094/api/biblioteca/importacion \
    -H "Content-Type: application/json" --data-binary @-                         # 413

for i in $(seq 1 120); do curl -s -o /dev/null -w "%{http_code}\n" \
  http://localhost:5094/api/mi-coleccion; done | sort | uniq -c   # 120 respuestas 401
curl -s -o /dev/null -w "%{http_code}\n" http://localhost:5094/api/mi-coleccion        # 429
curl -s -o /dev/null -w "%{http_code}\n" -H "X-Forwarded-For: 198.51.100.7" \
  http://localhost:5094/api/mi-coleccion                                               # 429
```

Sin token las respuestas son 401 porque el limitador va antes que la autenticación; con un `Authorization` válido son 200. El cuerpo grande se comprueba después que la cuota: el limitador va antes que el tope, así que esas peticiones también cuentan para el 429. El 429 se reinicia al cabo de un minuto o al reiniciar la API.

Para comprobar que la base sobrevive:

```bash
# crear una serie desde la web o por API
docker compose down               # la base no se borra
docker compose up -d
# la serie sigue ahí, una sola vez

docker compose down -v            # esto sí borra la base y el volumen
```

La API del contenedor solo escucha en tu máquina y exige token igual que fuera de él: sin las tres variables no arranca. No la publiques fuera de loopback.

### La imagen publicada, por digest

`compose.imagen.yaml` no construye: arranca la API desde el digest publicado en GHCR. Sirve para probar el artefacto que se firmó, no una reconstrucción local.

```bash
export AUTENTICACION_AUTHORITY="https://login.microsoftonline.com/<tenant>/v2.0"
# La audiencia es el client ID (GUID); la URI api:// va en el scope.
export AUTENTICACION_AUDIENCE="<client-id-de-la-api>"
export AUTENTICACION_CUENTA_PERMITIDA="<object id de la cuenta>"
COMICTECA_API_DIGEST="<digest completo del run>" docker compose -f compose.imagen.yaml up -d
docker compose -f compose.imagen.yaml ps   # api en healthy
curl http://localhost:5094/health
```

El digest lo imprime el run de `.github/workflows/container-publish.yml` en su resumen; también se pide al registro con `gh api`. Ya viene con el prefijo `sha256:` y se copia tal cual: repetirlo en la variable da `sha256:sha256:…` y el `pull` falla. Si el `pull` responde 401, la visibilidad del paquete sigue en privada: se cambia en el paquete de GHCR, no con un token. El mismo run publica y firma la imagen de la web (`comicteca-web`); este compose solo levanta la API porque la web no se sirve desde su imagen.

### Base con mínimo privilegio

El usuario del servicio no ve el esquema: las migraciones van por su propia cadena y el servicio escribe con un usuario sin DDL ([ADR 0009](adr/0009-dos-identidades-en-la-base.md)). El ensayo levanta un SQL Server desechable; no toca Azure ni la base local.

```bash
dotnet build Comicteca.slnx -c Release
scripts/comicteca-bd                    # contenedor desechable; borra base y claves al terminar
MANTENER=1 scripts/comicteca-bd         # igual, pero conserva los registros de la ejecución
```

- **Qué monta.** Un contenedor `comicteca-sql-ensayo` con `mcr.microsoft.com/mssql/server:2022-latest` en el puerto 14333 (unos 2,2 GB de imagen), la base `ComictecaEnsayo` y dos identidades: `comicteca_migra` con `db_owner` y `comicteca_app` con `db_datareader` y `db_datawriter`. Las claves se generan por ejecución con `openssl` y no se escriben en el repositorio.
- **Qué arranca.** El emisor OIDC de prueba de `tests/e2e` y la API en Production con `Datos:Proveedor=SqlServer`, `ConnectionStrings:Comicteca` (usuario limitado) y `ConnectionStrings:ComictecaMigraciones` (migrador). El token sale del mismo flujo `authorization_code` con PKCE, pedido con `curl`. Si el 5094 está ocupado, el script se detiene antes de arrancar: un «401» de otro proceso no puede pasar por resultado del ensayo.
- **Qué comprueba.** Siete cosas, y falla si alguna no se cumple: sin `ComictecaMigraciones` la API no arranca; el esquema lo aplica el migrador y deja historial; el sembrado del CSV y el alta y la baja de una serie y un tomo funcionan con el usuario limitado (201, 201, 204); `CREATE TABLE` con `comicteca_app` se rechaza por permisos; tampoco puede escribir en `__EFMigrationsHistory`; el alta y la baja dejaron su fila en `Auditoria` con los tomos que se llevó la baja; y no puede borrarla ni reescribirla. `comicteca_migra` sí puede, así que la denegación es del usuario.
- **Qué no prueba.** La oferta gratuita y el auto-pausado no salen de este ensayo sino del despliegue, comprobados el 29 de noviembre de 2026; el ensayo en contenedor sigue probando los permisos. Tampoco prueba la rotación de claves ni que la API no pueda leer la cadena del migrador, que la lee mientras migra al arrancar.


### Restaurar una copia

`scripts/comicteca-copia` deja un `.db` consolidado fuera del repositorio y `scripts/comicteca-restaura` lo devuelve al volumen. La copia se comprueba antes de pisar la base y el archivo restaurado conserva el dueño que tenía, para que la API siga escribiendo con su usuario.

```bash
scripts/comicteca-copia                                          # deja ~/copias/comicteca/comicteca-AAAA-MM-DD.db
scripts/comicteca-restaura ~/copias/comicteca/comicteca-2026-11-18.db
```

- **Qué comprueba.** `PRAGMA integrity_check` en `ok` y el recuento de series y tomos de la copia antes de restaurar; después, la pila vuelve a arrancar. Sin terminal hace falta `--si`, y el script se niega si el volumen no tiene ya una base que reemplazar.
- **Qué no prueba.** Que la copia se haya tomado hoy ni que exista una copia programada: se lanza a mano y para la pila. En Azure la copia la pone la plataforma y se comprobó el 29 de noviembre de 2026 restaurándola a un punto en el tiempo y contando las mismas filas.
- **En Azure.** Se restaura a un punto en el tiempo en una base nueva del mismo servidor, se cuenta lo mismo que en la base viva y se borran la base y la regla de cortafuegos que abrió la consulta. Se usó el 27 de diciembre de 2026 para verificar las migraciones y la recuperación de la colección real con una restauración anterior al despliegue de #111; la base restaurada y la regla temporal se borraron al terminar y la limpieza se comprobó (ver [bitácora](../bitacora/2026-12-27-verificacion-azure-recuperacion.md)):

  ```bash
  # Guarda el bloque en un script y ejecútalo con `bash`: la limpieza cubre
  # también una interrupción con Ctrl-C. --time apunta a diez minutos atrás,
  # dentro de la ventana de siete días; ajústalo si necesitas otro punto.
  limpiar() {
    az sql server firewall-rule delete --resource-group rg-comicteca-dev \
      --server sql-comicteca-dev-cus-ynl2xg --name consulta-local >/dev/null 2>&1
    az sql db delete --resource-group rg-comicteca-dev \
      --server sql-comicteca-dev-cus-ynl2xg \
      --name sqldb-comicteca-restaurada --yes >/dev/null 2>&1
  }
  trap limpiar EXIT
  trap 'trap - EXIT; limpiar; exit 130' INT TERM

  # 1. Validar la IP antes de tocar nada.
  IP=$(curl -4 -fsS https://ifconfig.me)
  [[ "$IP" =~ ^([0-9]{1,3}\.){3}[0-9]{1,3}$ ]] || { echo "IPv4 no válida: $IP"; exit 1; }

  # 2. Restaurar la base viva y abrir la IP de este equipo solo mientras dura la consulta.
  az sql db restore --resource-group rg-comicteca-dev \
    --server sql-comicteca-dev-cus-ynl2xg \
    --name sqldb-comicteca-dev-cus-ynl2xg \
    --dest-name sqldb-comicteca-restaurada \
    --time "$(date -u -d '10 minutes ago' +%Y-%m-%dT%H:%M:%SZ)"
  az sql server firewall-rule create --resource-group rg-comicteca-dev \
    --server sql-comicteca-dev-cus-ynl2xg --name consulta-local \
    --start-ip-address "$IP" --end-ip-address "$IP"

  # 3. Contar series, tomos, fichas, asociaciones y auditoría con un cliente
  #    SQL autenticado por Entra ID usando el token de `az account get-access-token`.
  #    Después, pulsa Intro.
  read -r -p 'Consulta hecha; pulsa Intro para limpiar: '

  # 4. La limpieza borra la regla y la base; se desarma y se comprueba el final.
  limpiar
  trap - EXIT INT TERM
  az sql db show --resource-group rg-comicteca-dev \
    --server sql-comicteca-dev-cus-ynl2xg \
    --name sqldb-comicteca-restaurada >/dev/null 2>&1 \
    && echo 'AVISO: la base restaurada sigue ahí'
  az sql server firewall-rule list --resource-group rg-comicteca-dev \
    --server sql-comicteca-dev-cus-ynl2xg -o table   # solo AllowAzureServices
  ```

  La consulta necesita un cliente que autentique con Entra ID; no hay contraseñas que usar. El servidor solo tiene una regla de servidor, `AllowAzureServices` (`0.0.0.0`), que no cubre un equipo de fuera de Azure; por eso la consulta abre su IP y la cierra al terminar.
- La prueba automática del viaje completo, sin Docker, es `CopiaSqliteTests`: copia una base temporal con la API de respaldo de SQLite, la restaura en un archivo nuevo y la lee con el mismo `DbContext`.

## 5. Presupuesto de conexiones y rendimiento

Con `Pooling=False` (ADR 0003), cada apertura es una conexión física nueva. El presupuesto que vigilan las pruebas es:

- **Lecturas:** toda lectura que hace varias consultas sobre el mismo contexto usa `LecturaEnUnaConexion`, que abre una conexión, ejecuta todas las consultas y la cierra al terminar, también si falla o se cancela. Las lecturas de una sola consulta abren y cierran exactamente una conexión y ejecutan un solo comando.
- **Escrituras que comprueban y guardan:** la importación CSV, el alta, la edición y la baja de fichas, la conciliación, la recuperación de tomos heredados y `AgregarTomoDeFichaAsync` abren una conexión y usan una transacción explícita. Confirman al guardar y revierten ante rechazo, conflicto o fallo de base. Las validaciones que no necesitan la base —CSV mal formado o conciliación inválida— terminan antes de abrir conexión o transacción.

Las pruebas `LecturaEnUnaConexionTests` (4) y `TransaccionesEnUnaConexionTests` (5) comparten los contadores de `PresupuestoDeConexiones.cs` y se ejecutan sobre SQLite con `Pooling=False`. La primera cubre las lecturas multiconsulta y las de una sola consulta, incluido el cierre ante fallo y cancelación. La segunda cubre los caminos de éxito, los rechazos y conflictos con rollback, las validaciones previas sin conexión, la recuperación de tomos heredados con una sola conexión y transacción explícita, y un fallo de base por trigger que revierte la importación y deja la base intacta.

**Deuda excluida:** los métodos `CrearSerieAsync`, `BorrarSerieAsync`, `AgregarTomoAsync` y `BorrarTomoAsync` de `EfSerieWriter` siguen sin transacción explícita y quedan fuera de este presupuesto; está anotada como deuda relacionada en `AGENTS.md` y en la [bitácora del 25 de diciembre](../bitacora/2026-12-25-latencia-listado-conexiones.md). `AgregarTomoDeFichaAsync` sí está cubierto. No se reactiva la agrupación de conexiones: `Pooling=False` se mantiene para no impedir que Azure SQL se auto-pause.

### Bench repetible

`scripts/medir-rendimiento.py` mide en caliente, y solo en lectura, el listado paginado con `porPagina=24` (páginas 1 y 2 alternas), el detalle de una serie de la página 1 y `/health`. Descarta las peticiones de calentamiento, exige que las páginas 1 y 2 sean distintas y no vacías y resume el rango y la mediana de tiempo total y hasta el primer byte. No imprime recuentos de la colección ni tamaños de respuesta, y falla si una ruta devuelve un estado inesperado o un cuerpo que no corresponde.

```bash
export COMICTECA_TOKEN="<token de lectura>"
python3 scripts/medir-rendimiento.py --base-url https://<api> --peticiones 10 --calentamiento 2

# Alternativa sin dejar el token en el entorno:
python3 scripts/medir-rendimiento.py --base-url https://<api> --token-file /ruta/al/token
```

El token nunca se pasa por argumento. El banco no mide el arranque en frío: el calentamiento lo deja fuera. Su autoprueba local se ejecuta en el CI con `python3 scripts/medir-rendimiento.py --autoprueba`.

### Humo posterior al despliegue

`scripts/humo-api-publicada.sh` se ejecuta en `container-publish.yml` después de comprobar que la revisión vigente es la nueva y que `/health` responde sano. Calienta `/health`, toma un número fijo de muestras y falla si el estado no es 200, el cuerpo no es `Healthy`, la mediana supera el umbral configurable —3000 ms por defecto— o, con `--exigir-protegida`, `/api/mi-coleccion` sin token no responde 401. Un fallo deja fallar el trabajo y dispara el paso de rollback, que comprueba también la revisión anterior; ese camino todavía no se ha ejercitado en un despliegue real.

La telemetría inmediata del humo es el resumen del run (`$GITHUB_STEP_SUMMARY`), con el rango, la mediana y el umbral. Application Insights sigue sin desplegarse: su diseño está en [`costes-observabilidad.md`](costes-observabilidad.md). El script se puede lanzar a mano con:

```bash
scripts/humo-api-publicada.sh https://<api> --umbral-ms 3000 --exigir-protegida
```

Su autoprueba local se ejecuta en el CI con `./scripts/humo-api-publicada.sh --autoprueba`.

## 6. Publicar la web

La web publicada no lleva valores de sesión en el repositorio. Se generan al publicar, con el mismo nombre de variable que usa la API ([ADR 0007](adr/0007-valores-de-sesion-en-el-despliegue.md)):

```bash
Autenticacion__Authority="https://login.microsoftonline.com/<tenant>/v2.0" \
Autenticacion__ClientId="<client id de Comicteca Web>" \
Autenticacion__ApiScope="api://comicteca-api/acceso" \
  dotnet publish src/Comicteca.Web -c Release -o /tmp/comicteca-publicada
```

Un despliegue añade `-p:ExigirSesion=true` para que la falta de valores detenga la publicación. Publica fuera del repositorio: el archivo lleva los valores del tenant.

- Si falta uno de los tres, el publish se detiene y nombra el que falta.
- Sin ninguno se publica con `{ }`: el archivo existe y el runtime lo pide, pero la web arranca con una pantalla que nombra la configuración que falta. Es lo que permite que la prueba de interfaz intercepte el archivo.
- `appsettings.Development.json` no se publica nunca: lleva los valores del tenant que solo sirven en local.

El CI comprueba cuatro casos en «Compilación y pruebas»: sin valores exige el archivo vacío, con valores de prueba exige que lleguen al archivo y a su variante comprimida, con uno solo exige que el publish se detenga nombrando el que falta, y con `ExigirSesion=true` exige que se detenga sin ninguno.

## 7. Checklist manual

La prueba automática usa Chromium. Antes de cerrar un cambio de interfaz, repásalo también a mano con las herramientas del navegador en los cinco anchos —320, 375, 768, 1024 y 1440 px—:

1. La portada se llama «Mi colección» y muestra la búsqueda por EAN/ISBN y el botón «Escanear código» visibles de entrada, fuera del panel de filtros; con el CSV de demostración muestra el recuento de `Tengo` y `Leído` y las obras agrupadas por título y editorial.
2. Los filtros de editorial y texto llaman a `/api/mi-coleccion` con `texto` o `editorial` además de `pagina` y `porPagina`; cambiar cualquiera de los dos vuelve a la página 1. Cambiar de página pide al servidor, muestra «Actualizando», bloquea el paginado y mantiene la página anterior mientras espera.
3. Buscar un código EAN/ISBN válido del Catálogo muestra la ficha con su título, editorial, número, edición y código, con los botones `Tengo` y `Leído` independientes; las cuatro combinaciones se pueden marcar y desmarcar, incluido `Leído` sin `Tengo`. Al quitar las dos marcas la asociación desaparece y no queda hueco vacío.
4. Un código válido que no está en el Catálogo muestra el mensaje clásico y un enlace al Catálogo; un código inválido se rechaza sin consultar como si existiera. Nunca se crea una ficha ni un tomo al buscar o escanear.
5. Abrir una obra lleva a `/obra/{ObraId}?editorial=` y muestra todas las fichas del Catálogo de esa obra y editorial, cada una con sus dos botones de estado y el enlace «← Mi colección»; un 404 explica que la obra no está en el catálogo sin romper la página.
6. Con cámara, al pulsar «Escanear» se pide el permiso en ese momento, se lee el código y se alimenta la búsqueda; si se niega el permiso, no hay cámara o el navegador o dispositivo no lee, se explica y se puede teclear el código. Nada de vídeo o fotogramas sale del dispositivo; en la web solo funciona en contexto seguro. La cabecera `Permissions-Policy` permite cámara solo al propio origen y la CSP no registra violaciones al cargar el respaldo empaquetado; al leer, cancelar o salir la cámara se apaga. En Android el permiso `CAMERA` no se pide al abrir la aplicación.
7. El Catálogo vive en `/biblioteca` (web) y en la pantalla «Catálogo» (Android), separado de Mi colección: busca por título, colección, editorial, número y código normalizado, pagina de 24 en 24 y abre la ficha. No ofrece «Lo tengo», ni «Nueva serie», ni alta de tomos desde la ficha.
8. Crear una ficha del Catálogo exige los campos obligatorios, muestra las validaciones por campo y su motivo, normaliza el código y avisa del 409 por EAN o clave natural duplicada; editar una ficha actualiza el código derivado de los tomos heredados enlazados; borrar una ficha con asociaciones las elimina y solo devuelve 409 si queda un `Tomo` heredado que la referencia, y pide confirmación antes de desaparecer.
9. La importación CSV del Catálogo acepta `Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan`, muestra errores por fila, campo y motivo con 400 `ValidationProblem` y un lote inválido no deja cambios. En web se puede pegar o cargar un archivo de hasta 1 MB y se limpian los filtros antes de recargar; en Android se pega el texto CSV y se recarga sin filtros de código ni número.
10. La cuarentena se abre desde el menú de la cuenta o el inicio en una pantalla propia separada de Mi colección y del Catálogo; muestra carga, vacío, error con reintento y, si hay filas, cada una con la marca «sin conciliar», serie, editorial, número, edición y código cuando lo trae, sin botones ni enlaces de editar, borrar, crear o enlazar; no suma filas a los recuentos de Mi colección ni del Catálogo.
11. La cabecera lleva la marca y la cuenta en un menú desplegable con el cierre de sesión; el pie es el de la identidad —marca, «Volver arriba» y copyright— en la entrada, Mi colección y el detalle. La pestaña usa la baldosa y la instalación conserva el icono de la aplicación. El pie no enlaza al repositorio ni a la licencia y declara que es una aplicación personal.
12. No hay scroll horizontal ni controles cortados en ninguno de los cinco anchos —320, 375, 768, 1024 y 1440 px—; el foco se ve al tabular y el objetivo táctil mide al menos 44 px.
13. El panel de filtros se pliega con su botón y a 1440 px la rejilla se reparte en tres columnas sin huecos vacíos ni tarjetas estiradas; al estrechar pasa a dos y a una columna, y el panel ocupa el ancho en móvil.
14. Desde el menú de la cuenta se abre el diagnóstico y el aviso de privacidad, y la entrada enlaza el aviso antes de la sesión; el diagnóstico muestra versión, API, estado, latencia, cuenta y caducidad del token, sin ningún identificador de la colección. El aviso de privacidad abre desde la entrada y desde el menú, tiene ruta `/privacidad`, enlaza al aviso privado de vulnerabilidades con `rel="noopener noreferrer"` y no desborda en los cinco anchos.
15. Tras el cierre de sesión se vuelve al inicio, no quedan tokens en el almacenamiento del navegador y nada de lo que quede obtiene un 200; al recargar con sesión, la sesión sobrevive.
## 8. Límites

- La cobertura se mide en el contrato compartido y en el núcleo Android: umbral del 80 % de línea en `Comicteca.Client`, con 86,86 % medido en local el 25 de diciembre de 2026 sobre 69 pruebas, y umbral del 70 % en `Comicteca.App.Core`, con 85,43 % medido con 219 pruebas; en el núcleo queda excluido el código generado de los eventos de registro mediante `ExcludeFromCodeCoverage`. No se ha remedido la cobertura tras el lote del 27 de diciembre de 2026, que dejó 71 pruebas del contrato y 245 del núcleo. La interfaz de Blazor no tiene pruebas de componente y se cubre con la e2e.
- La pasada local del 27 de diciembre de 2026 cerró con 458 pruebas .NET (387 de la API y el dominio y 71 del contrato compartido) y 245 del núcleo Android en verde, y `dotnet format` sin cambios; las 184 comprobaciones e2e web se ejecutaron en verde el 27 de diciembre de 2026 con la UI de fuentes y conflictos, y las 25 comprobaciones de privacidad se ejecutaron en verde el 27 de diciembre de 2026. El APK del modelo nuevo se compiló y la e2e Android se ejecutó en el emulador API 35 con **84 comprobaciones en verde** el 27 de diciembre de 2026; la compilación Release con AOT/trimming comprobada en local y la pasada histórica del emulador (54 comprobaciones del flujo anterior) son del 25 y 22 de diciembre de 2026. `prueba-cabeceras.js` no se ha podido validar contra el servidor de desarrollo (no aplica cabeceras nginx) y queda pendiente contra contenedor o perfil de producción.
- Safari, lectores de pantalla, cámara real en navegador y dispositivos móviles reales siguen sin probarse. Las pruebas automáticas de lector usan cámara simulada, permiso denegado o un escáner falso y no acreditan enfoque, cámara trasera, `BarcodeDetector`, `@zxing/library` ni `ZXing.Net.Maui.Controls` en ejecución real; la compilación Release con AOT/trimming de Android sí se comprobó en local el 25 de diciembre de 2026; el lote del 26 añade estados de cuenta y la e2e Android reescrita se ejecutó el 27 de diciembre de 2026 con 84 comprobaciones en el emulador API 35.
- Las migraciones de Biblioteca, Cuarentena, `AsociacionesCuenta` y `ProcedenciaExternas` y la recuperación de la colección real se verificaron en Azure SQL el 27 de diciembre de 2026 con una restauración previa al despliegue de #111, comparada contra la base viva y borrada al terminar; la conciliación de la colección real sigue pendiente. El mantenimiento del Catálogo, la importación, las asociaciones, la sincronización y los conflictos se han probado en local con SQLite, datos de demostración y descargador falso en memoria, y la reclamación de filas `cuenta-migrada` se comprobó además en Azure SQL al arrancar sin marcadores pendientes. Las fuentes externas reales no se han probado: la configuración local (`FuentesExternas:Fuentes` en `appsettings.Local.json`, variables `FuentesExternas__...` o secretos) nunca se versiona ni se usa en el CI.
- El ensayo con Compose no se ejecuta en el CI: el CI construye y escanea las dos imágenes y publica las dos con SBOM y firma, pero levantar la pila es local.
- La API y la web exigen token en todos los entornos: en Development ya no se apaga y no hay forma de arrancarlas sin los valores del registro. La sesión del navegador se probó contra el tenant real el 12 de noviembre de 2026 y, desde el 13, la prueba de interfaz entra con el emisor de prueba; desde el 22 comprueba que el cierre de sesión vacía el almacenamiento y que la cuarentena web recorrió sus estados y su solo lectura. El 25 de diciembre de 2026 la e2e web cerró con 156 comprobaciones del flujo anterior y el 26 de diciembre de 2026 con 175 del modelo de Catálogo y estados de cuenta, incluida la sesión que sobrevive a recargar. El alta con el tenant real sigue pendiente. La pantalla Android de cuarentena se recorrió con sesión en el emulador el 22 de diciembre de 2026 contra el emisor de prueba (e2e de 54 comprobaciones del flujo anterior); la e2e Android se ejecutó en el emulador API 35 con 84 comprobaciones en verde el 27 de diciembre de 2026; faltan el login con la cuenta real y la prueba en un móvil físico. La cámara real sigue sin probar en navegador y móvil.

## Problemas típicos

- **El puerto está ocupado.** `fuser -k 5077/tcp 5094/tcp 5095/tcp`, cambia los puertos con `ASPNETCORE_URLS` y `COMICTECA_*_PORT` en la prueba de interfaz, o usa otros puertos locales.
- **La web carga en blanco y la consola da 404 en `_framework`.** Al publicar, .NET 10 sirve el script de Blazor con huella (`blazor.webassembly.<hash>.js`). `index.html` debe llevar el marcador `#[.{fingerprint}]`; el servidor de desarrollo oculta el fallo, nginx no.
- **La lista no carga y la consola habla de CORS.** Estás entrando por `127.0.0.1` en vez de `localhost`, o por un puerto distinto del permitido (5077 por defecto o el fijado en `COMICTECA_WEB_PORT`).
- **Quieres empezar con la base limpia.** Borra `src/Comicteca.Api/comicteca.db` o arranca con otra cadena de conexión; el CSV de demostración se vuelve a sembrar.
