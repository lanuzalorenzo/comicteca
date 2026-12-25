# 0017 — Listado paginado y filtrado en la API

**Fecha:** 21 de diciembre de 2026
**Estado:** Aceptada (implementada y verificada en local; desplegada y medida en Azure el 21 de diciembre de 2026; corrección de las conexiones desplegada y medida en Azure el 25 de diciembre de 2026 en la revisión `manual-fc7929e-1`; quedan abiertos el arranque en frío y el desglose por consulta)

## De qué iba

`GET /api/series` devolvía toda la colección agrupada, con todos sus tomos, en una sola respuesta. La web y el cliente Android cargaban la lista completa en memoria y hacían en el cliente el filtrado por texto y editorial, el corte de 24 en 24 y el cálculo de las editoriales. Con el conjunto de demostración no se nota, pero el coste de cada visita crecía con la colección: más filas leídas y serializadas, más bytes por la red y el mismo trabajo repetido en cada cliente.

La petición de rendimiento del propietario pide atacar primero la carga inicial sin cambiar el alcance de producto: sigue siendo una aplicación de uso propio, con una sola cuenta, pero con la disciplina de un despliegue de producción.

## Qué decidí

1. **Una página por petición, con el contrato explícito.** `GET /api/series` acepta `pagina`, `porPagina`, `texto` y `editorial`, y devuelve `PaginaDeSeriesDto`: las series de la página (`Series`), la página efectiva (`Pagina`), los elementos por página (`PorPagina`), el total filtrado (`Total`), los totales de toda la colección (`TotalSeries`, `TotalTomos`) y la lista completa de `Editoriales`. Los clientes no necesitan una segunda llamada para pintar el resumen, el selector de editorial ni el paginado.
2. **La API normaliza la entrada.** `ConsultaDeSeries.Crear` fija la página mínima en 1, el tamaño entre 1 y 100 (24 por defecto), recorta los filtros y convierte los vacíos en `null`. Si la página pedida supera la última, se ajusta a la última válida. El orden es determinista: título y, después, identificador.
3. **El filtrado conserva la semántica anterior.** `texto` busca sin distinguir mayúsculas en el título o en la editorial; `editorial` exige coincidencia exacta sin distinguir mayúsculas. Las dos comparaciones se hacen con `ToLower()` traducido a SQL, que es la forma que EF Core traduce en SQLite y Azure SQL; las reglas de análisis que no entienden de esa traducción se silencian en el bloque concreto y con el motivo escrito al lado. En SQLite, `lower()` solo pliega ASCII, así que `SqliteUnicodeLowerInterceptor` lo registra por conexión con `ToLowerInvariant` para que tildes y mayúsculas coincidan con C#; SQL Server ya lo resuelve con su intercalación, y el interceptor no hace nada fuera de una conexión SQLite.
4. **Un solo lector acotado.** `EfSerieReader.ListarAsync` cuenta las series filtradas, lee solo la página pedida, carga los tomos solo de los identificadores de esa página, y calcula los totales y las editoriales con consultas propias. Todas las lecturas usan `AsNoTracking`. Ya no se materializa la colección entera con `Include` de tomos.
5. **El contrato compartido manda en los dos clientes.** `PaginaDeSeriesDto` y `ApiRutas.Listado` viven en `Comicteca.Client` y están registrados en la serialización de origen; la web y `Comicteca.App.Core` los consumen. La web y `InicioViewModel` vuelven a pedir al servidor al cambiar de página o de filtro, reinician la página al cambiar un filtro, muestran los totales, editoriales y página que devuelve la API, y cancelan o descartan respuestas antiguas cuando llega una búsqueda nueva. La lista deja de viajar en el cuerpo de la respuesta como `List<SerieDto>`. El DTO del servidor (`PaginaDeSeriesDto`, `SerieDto` y `TomoDto`) vive en `Comicteca.Application` para que la capa de aplicación no dependa del cliente; el contrato del cliente vive en `Comicteca.Client`, y `ContratoDelListadoTests` comprueba que la página que serializa el servidor se deserializa con el contrato del cliente sin perder campos.

## Qué otras opciones tenía

- **Seguir filtrando y paginando en el cliente.** Es lo más simple y ya estaba probado, pero no ataca el problema: el servidor seguiría leyendo y enviando todo en cada visita y el coste seguiría creciendo con la colección.
- **Paginar en el servidor sin totales ni editoriales.** Ahorraría la lista completa, pero obligaría a otra llamada para el resumen y el selector o a calcularlos con datos incompletos. El contrato único evita esa coreografía.
- **Paginación por claves (`keyset`).** Evita el `OFFSET`, pero no es lo que necesita esta interfaz, que muestra página y total; el catálogo es pequeño y ordenado, y la paginación por desplazamiento con un tamaño máximo de 100 es suficiente y más legible.
- **Cachear el listado o usar compresión a medida.** Añadiría invalidación en cada alta y baja y no hay medida que demuestre que compense; primero se acota lo que se lee y lo que se envía.
- **Cambiar a AOT o recorte de WebAssembly en este mismo lote.** El publish local avisa de que falta el workload `wasm-tools`; instalarlo y medir el arranque es un cambio aparte, y no hay todavía una medida del despliegue que demuestre que sea el siguiente cuello.

## Qué gano y qué pierdo

Gano que la respuesta y la lectura de base estén acotadas por página y que el filtrado ocurra una vez, en el servidor, con los mismos resultados en web y Android. La web publicada mantiene su carga inicial de recursos, pero la consulta del listado ya no escala con el número de series ni de tomos.

Pierdo la lectura completa en una sola petición y rompo el contrato anterior de `/api/series`; por eso la web y Android cambian en el mismo lote y la suite de contrato cubre la página, los totales, las editoriales, la normalización y los filtros. El tope de 100 por página evita que un cliente pida la colección entera con un `porPagina` desmesurado. El texto de búsqueda y la editorial viajan en la URL; el registro de la app Android usa solo la ruta sin consulta y la API no registra las lecturas, y sigue siendo un único propietario el que usa la API.

## Medida en Azure

### Versión anterior

El 21 de diciembre de 2026, con autorización del propietario y en solo lectura, se midió la revisión desplegada `ca-comicteca-dev-eus2-ynl2xg--0000004` (anterior a este ADR) con un token de cliente público con consentimiento existente. No se cambió infraestructura ni se desplegó Application Insights; el despliegue no tiene `APPLICATIONINSIGHTS_CONNECTION_STRING`, así que no hay `AppRequests` históricos y las cifras salen de métricas de plataforma y de sondas sintéticas.

- La revisión desplegada no reconoce los parámetros del listado —página, elementos por página, texto y editorial—: sigue devolviendo la colección completa.
- Tras esperar a que la revisión bajara a 0 réplicas, la primera petición a `/api/series` respondió 200 con la respuesta completa de la colección real en 31,64 s de tiempo total y 31,31 s hasta el primer byte. La base estaba `Online` (`autoPauseDelay` de 60 minutos), así que esta muestra mide sobre todo el arranque en frío de Container Apps, no la reanudación de Azure SQL.
- En caliente tras ese arranque, `/api/series` tardó 1,38–1,43 s en total y 1,17–1,22 s hasta el primer byte; en una tanda anterior, 1,03–1,29 s y 0,83–1,09 s. `/health` caliente tarda 0,34–0,42 s.
- El plan de Container Apps es `minReplicas: 0` y `maxReplicas: 1`; Azure SQL tiene `autoPauseDelay` de 60 minutos. La primera visita tras escala a cero incluye el arranque de Container Apps, las migraciones y la siembra del arranque; no está desglosado cuánto aporta cada parte. La pausa de SQL no llegó a activarse en esta medida y queda por comprobar en una inactividad más larga.

### Revisión paginada

La paginación nueva está desplegada en la revisión `ca-comicteca-dev-eus2-ynl2xg--0000005` desde el 21 de diciembre de 2026, con la imagen firmada `ghcr.io/lanuzalorenzo/comicteca-api@sha256:75e5a8f2814d746f70cac32cd4eccf50f9ced97319d0346174b6477a74f99982`. Se midió el mismo día en solo lectura, con un token de cliente público y tras confirmar con la CLI de Azure que la revisión tenía 0 réplicas:

- La primera petición a la primera página con 24 por página respondió 200 en 31,65 s de tiempo total y 31,65 s hasta el primer byte. La base estaba `Online` (`autoPauseDelay` de 60 minutos), así que la muestra mide sobre todo el arranque en frío de Container Apps, igual que la versión anterior; no se separó el tiempo de migraciones y siembra ni el de la primera conexión.
- En caliente, tras ese arranque, `pagina=1` y `pagina=2` tardaron 2,74–3,81 s en total y hasta el primer byte (dieciséis peticiones alternas en dos tandas), y `/health` 0,34–0,67 s en tres muestras. La página en caliente es más lenta que los 1,38–1,43 s de la versión anterior; esta medida no desglosa el tiempo por consulta ni el despliegue tiene Application Insights, así que en ese momento no permitía atribuir la diferencia a una causa concreta. El desglose por consulta no se hizo y queda pendiente; la revisión posterior formula una atribución razonada, no una medición.
- `pagina=1` y `pagina=2` devuelven páginas distintas, ambas con 24 series y la misma forma de totales y editoriales; el tamaño exacto de la respuesta y el recuento de la colección no se publican.

## Medida local

Prueba sintética del 21 de diciembre de 2026 sobre SQLite en temperatura, con 1000 series y 5000 tomos: siete ejecuciones tras calentar, mediana de la consulta más el DTO y tamaño del JSON con la configuración de los clientes. La consulta antigua se reprodujo en el mismo banco como la lectura completa con `Include` de tomos, que es lo que hacía `EfSerieReader.ListarAsync` antes de este ADR.

| Caso | JSON | Mediana |
|---|---|---|
| Lista completa anterior | 540 KB | 39,3 ms |
| Página de 24 actual | 13,1 KB | 2,2 ms |

Es una medida local de la lectura y la respuesta, no del despliegue: no incluye red, arranque en frío ni la pausa de Azure SQL.

## Cómo se comprueba

En local, con los comandos de `AGENTS.md` §Verificación: `dotnet build Comicteca.slnx -c Release -warnaserror`, `dotnet test Comicteca.slnx -c Release --no-build`, `dotnet format Comicteca.slnx --verify-no-changes --no-restore` y `dotnet test tests/Comicteca.App.Tests/Comicteca.App.Tests.csproj -c Release`.

Las pruebas que sostienen el cambio están en `tests/Comicteca.Tests/SeriesApiTests.cs` —página, totales, editoriales, normalización de página y tamaño, ajuste de página fuera de rango y filtros por texto y editorial—, `tests/Comicteca.Tests/FiltroUnicodeTests.cs` —tildes y mayúsculas en SQLite—, `tests/Comicteca.Tests/ContratoDelListadoTests.cs` —compatibilidad servidor-cliente—, `tests/Comicteca.Tests/LecturaEnUnaConexionTests.cs` —una sola conexión en las lecturas de varias consultas y cierre ante error o cancelación—, `tests/Comicteca.Client.Tests/ListadoTests.cs` y `tests/Comicteca.App.Tests/InicioViewModelTests.cs` —paginación, filtros, cancelación de una búsqueda anterior, recarga al desaparecer la editorial filtrada y `ApiRutas.Listado`—. La e2e `tests/e2e/prueba-web.js`, con un CSV sintético de 30 series en `tests/e2e/coleccion-e2e.csv`, espera las respuestas de la API con `editorial` y `texto`, prueba Siguiente y Anterior y comprueba que mientras espera la respuesta se marca `aria-busy`, se bloquea el paginado, sigue visible la página anterior y se muestra «Actualizando».

## Revisión posterior (25 de diciembre de 2026)

La regresión en caliente se atribuye —como deducción del código y de EF Core, no como medición en Azure— a la interacción entre el `Pooling=False` del ADR 0003 y las hasta siete consultas secuenciales que introdujo este ADR: sin agrupación, EF Core abre una conexión física por operación, con su inicio de sesión y autenticación, y la página en caliente podía pagar hasta siete conexiones donde la versión anterior pagaba una. La paginación no se revirtió: se mantuvo el alcance acotado y se añadió `LecturaEnUnaConexion` para que las lecturas de varias consultas compartan una sola conexión y la cierren al terminar, sin tocar `Pooling=False` ni impedir la auto-pausa de Azure SQL.

La corrección se desplegó el 25 de diciembre de 2026 en la revisión `ca-comicteca-dev-eus2-ynl2xg--manual-fc7929e-1` con la imagen firmada `ghcr.io/lanuzalorenzo/comicteca-api@sha256:75f8fb9f96c382eea84951e9cf13daecfb4f76befd60bb8a9972d63efde9ef46` (el digest de `fc7929e`), preservando `Pooling=False`, `minReplicas: 0`, `maxReplicas: 1` y `Single`. El trabajo automático `deploy-api` falló su primer run por el límite de 54 caracteres del nombre de revisión, que se corrigió en el PR #104, así que la medida se hizo sobre la revisión manual con el mismo digest firmado. Después, el run 51850200762 de `main` desplegó la imagen de `6d564ef` en la revisión `ca-comicteca-dev-eus2-ynl2xg--api-6d564ef-50200762-1` con `/health` `Healthy`; la medida no se repitió sobre esa revisión y el camino de rollback no se ha ejercitado.

Se midió en solo lectura con un token de cliente público, tras calentar la réplica y descartar la primera petición:

- Dieciséis peticiones alternas a `pagina=1` y `pagina=2` con `porPagina=24` respondieron 200 en 1,69–4,44 s en total y hasta el primer byte, con mediana de 2,23 s (página 1: 2,19 s; página 2: 2,26 s). Las páginas siguen siendo distintas y ambas traen 24 series; el tamaño exacto de la respuesta y el recuento de la colección no se publican. Frente a los 2,74–3,81 s del 21 de diciembre, la mediana baja, pero la horquilla se solapa y no hay una comparación A/B en el mismo momento: la medida no permite cerrar la atribución a las conexiones repetidas.
- La carga de una serie concreta (`GET /api/series/{id}`) tardó 1,38–1,95 s en total y hasta el primer byte en cinco peticiones, mediana 1,48 s.
- `/health`, que no lee la base, tardó 0,83–1,61 s en tres muestras: también por encima de los 0,34–0,67 s del 21 de diciembre, lo que apunta a una latencia general incluso sin leer la base.

El arranque en frío no se midió en esta tanda —se hizo calentamiento previo— y sigue siendo una deuda aparte, no explicada por esta corrección: coincide con la versión anterior y hay que separar el peso de `minReplicas: 0`, las migraciones y la siembra. El caso completo está en la [entrada de la bitácora del 25 de diciembre de 2026](../../bitacora/2026-12-25-latencia-listado-conexiones.md).
