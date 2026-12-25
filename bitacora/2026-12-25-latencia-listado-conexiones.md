# 25 de diciembre de 2026 — Deuda técnica en la carga del listado: una conexión por consulta

Entrada ligada al [ADR 0017](../docs/adr/0017-listado-paginado-en-la-api.md), al [ADR 0003](../docs/adr/0003-hospedaje-de-la-api.md) y a la tabla de [capacidades](../docs/capacidades.md). El motivo de cada cambio va en el commit; aquí queda el caso, el origen de la deuda y la corrección.

## El síntoma

El [ADR 0017](../docs/adr/0017-listado-paginado-en-la-api.md) recoge la comparación medida en Azure el 21 de diciembre de 2026: la página paginada en caliente empeoró frente a la versión anterior aunque leía y enviaba muchos menos datos, y `/health`, que no lee la base, no se degradó. La primera petición tras escala a cero mantuvo un tiempo parecido al de la versión anterior. Esa medición no tenía desglose por consulta ni Application Insights en el despliegue.

## Por qué nació la deuda

No fue un fallo de una sola línea, sino la interacción de dos decisiones correctas por separado:

1. **Agrupación de conexiones desactivada (ADR 0003).** Para que Azure SQL serverless pueda auto-pausar y no consumir la cuota gratuita, la cadena de la aplicación fija `Pooling=False`. Una conexión viva en un pool impediría el auto-pausado. La decisión sigue siendo válida.
2. **Listado con varias consultas (ADR 0017).** Para paginar, filtrar y devolver totales y editoriales sin traer la colección entera, `EfSerieReader.ListarAsync` pasó de una lectura con `Include` a hasta siete consultas secuenciales: total filtrado, página, tomos de la página, fichas de catálogo, total de series, total de tomos y editoriales. Las de tomos y fichas se omiten cuando no hay identificadores, así que el número real depende de la página.

EF Core abre y cierra la conexión en cada operación cuando la conexión no se ha abierto explícitamente antes. Con `Pooling=False`, cada apertura es una conexión física nueva. De ahí se deduce —es una atribución razonada, no una medición en Azure— que la versión anterior pagaba un inicio de sesión y la paginada podía pagar hasta siete, con TLS, inicio de sesión y, cuando aplica, obtención del token de Entra ID. La confirmación requiere desplegar la corrección y repetir las mediciones.

La deuda estaba escondida por tres motivos:

- **El coste no era visible en SQLite.** La prueba sintética local medía consulta y DTO sobre SQLite, sin red, sin autenticación de Azure ni inicio de sesión TLS. En ese banco la página de 24 tardaba 2,2 ms y la lista completa 39,3 ms; el problema de conexiones no aparecía.
- **La configuración que lo provocaba vivía lejos del lector.** `Pooling=False` está en `SqlServerComicteca` y en la infraestructura, mientras que la multiplicación de consultas estaba en `EfSerieReader`. Nada obligaba a que ambos cambios se miraran juntos.
- **No había una prueba que contara conexiones.** Las pruebas de contrato comprobaban el contenido de la página, los filtros y los totales, pero no cuántas veces se abría la conexión. Tampoco había Application Insights en el despliegue para desglosar el tiempo por consulta.

El arranque en frío es una deuda distinta: coincide con el tiempo de la versión anterior y no lo explica la multiplicación de conexiones en caliente. En su duración intervienen la escala a cero de Container Apps (`minReplicas: 0`), las migraciones y la siembra del arranque, sin un desglose que separe cuánto aporta cada parte. No se corrige con este cambio y sigue pendiente de una decisión de coste y arquitectura.

## Cómo se ha corregido

Se añadió `LecturaEnUnaConexion`, un ayudante interno de Infrastructure que abre la conexión una vez, ejecuta la lectura completa y la cierra en un `finally`, incluso si la lectura falla o se cancela.

Se aplicó a las lecturas que hacen más de una consulta:

- `EfSerieReader.ListarAsync`: las consultas del listado comparten una sola conexión física.
- `EfSerieReader.ObtenerAsync`: la serie con sus tomos y la carga de fichas comparten conexión.
- `EfSerieReader.ObtenerPorCodigoAsync`: la búsqueda del tomo y la carga de su ficha comparten conexión.
- `EfBibliotecaReader.BuscarAsync`: el recuento y la página de la Biblioteca comparten conexión.
- `EfBibliotecaReader.BuscarConExistenciaAsync`: el endpoint `GET /api/biblioteca/fichas?codigo=` comprueba la existencia del código en la misma conexión cuando la búsqueda no devuelve resultados, en vez de abrir otra. Si el código existe pero otro filtro combinado deja la página vacía, sigue respondiendo 200 con página vacía; si no existe, 404.

Las lecturas de una sola consulta se quedaron como estaban. No se tocó `Pooling=False`, no se añadió caché y no cambió el contrato de la API. La conexión se cierra al terminar cada lectura del ayudante, así que no queda ninguna conexión viva al acabar esas peticiones que impida la auto-pausa de Azure SQL.

## Evidencia local

- `tests/Comicteca.Tests/LecturaEnUnaConexionTests.cs`: tres pruebas con SQLite y `Pooling=False`. Un `DbConnectionInterceptor` cuenta aperturas y cierres y comprueba que el listado, el detalle, la búsqueda por código y la búsqueda de la Biblioteca —incluidos el código inexistente y el código existente con un filtro que deja la página vacía— abren y cierran una sola conexión; además, que la conexión se cierra si la lectura falla o se cancela.
- `dotnet build Comicteca.slnx -c Release -warnaserror`: sin avisos ni errores.
- `dotnet test Comicteca.slnx -c Release --no-build`: **382 pruebas .NET correctas** en el árbol de trabajo del 25 de diciembre tras integrar `main` (318 de la API y el dominio, 64 del contrato compartido).
- `dotnet format Comicteca.slnx --verify-no-changes --no-restore`: sin cambios.
- `gitleaks detect --source . --redact --verbose --exit-code 2`: sin hallazgos en 142 commits.

La comparación de tiempos local y de Azure está en el [ADR 0017](../docs/adr/0017-listado-paginado-en-la-api.md). Esta entrada no sustituye una medición desplegada: la atribución de la regresión en caliente a las conexiones repetidas sigue pendiente de confirmarla en Azure.

## Qué sigue pendiente

- **Desplegar y medir en Azure.** El código está corregido y validado en local, pero la regresión solo se puede dar por cerrada cuando se despliegue la nueva imagen y se repitan las mediciones de página en caliente. El despliegue y cualquier cambio de Azure requieren autorización explícita del propietario. Si las páginas bajan respecto a la medición del 21 de diciembre, se confirmará la atribución; si no, habrá que revisar la ruta desplegada o añadir telemetría por consulta.
- **Arranque en frío.** Sus 31,65 s no cambian con esta corrección. Las opciones son asumir el coste de mantener una réplica mínima (`minReplicas: 1`), sacar migraciones y siembra del arranque o aceptar el arranque en frío como contrapartida de la escala a cero. Es una decisión de coste y producto, no un cambio técnico automático.
- **Medición desglosada.** Si vuelve a aparecer una regresión, conviene tener telemetría o métricas por consulta antes de tocar más código; hoy el despliegue no tiene Application Insights.

## Deuda relacionada no corregida

Los métodos de escritura de `EfSerieWriter` que aún no usan transacción explícita (`CrearSerieAsync`, `BorrarSerieAsync`, `AgregarTomoAsync` y `BorrarTomoAsync`) encadenan comprobaciones y `SaveChanges` con aperturas implícitas de conexión. Quedan fuera de esta corrección, centrada en el listado y en las lecturas de Biblioteca; la regla para futuras lecturas de varias consultas está en `AGENTS.md` §Arquitectura.
