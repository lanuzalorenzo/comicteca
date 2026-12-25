# 25 de diciembre de 2026 — Deuda técnica en la carga del listado: una conexión por consulta

Entrada ligada al [ADR 0017](../docs/adr/0017-listado-paginado-en-la-api.md), al [ADR 0003](../docs/adr/0003-hospedaje-de-la-api.md) y a la tabla de [capacidades](../docs/capacidades.md). El motivo de cada cambio va en el commit; aquí queda el caso, el origen de la deuda y la corrección.

## El síntoma

El [ADR 0017](../docs/adr/0017-listado-paginado-en-la-api.md) recoge la comparación medida en Azure el 21 de diciembre de 2026: la página paginada en caliente empeoró frente a la versión anterior aunque leía y enviaba muchos menos datos, y `/health`, que no lee la base, no se degradó. La primera petición tras escala a cero mantuvo un tiempo parecido al de la versión anterior. Esa medición no tenía desglose por consulta ni Application Insights en el despliegue.

## Por qué nació la deuda

No fue un fallo de una sola línea, sino la interacción de dos decisiones correctas por separado:

1. **Agrupación de conexiones desactivada (ADR 0003).** Para que Azure SQL serverless pueda auto-pausar y no consumir la cuota gratuita, la cadena de la aplicación fija `Pooling=False`. Una conexión viva en un pool impediría el auto-pausado. La decisión sigue siendo válida.
2. **Listado con varias consultas (ADR 0017).** Para paginar, filtrar y devolver totales y editoriales sin traer la colección entera, `EfSerieReader.ListarAsync` pasó de una lectura con `Include` a hasta siete consultas secuenciales: total filtrado, página, tomos de la página, fichas de catálogo, total de series, total de tomos y editoriales. Las de tomos y fichas se omiten cuando no hay identificadores, así que el número real depende de la página.

EF Core abre y cierra la conexión en cada operación cuando la conexión no se ha abierto explícitamente antes. Con `Pooling=False`, cada apertura es una conexión física nueva. De ahí se deduce —es una atribución razonada, no una medición en Azure— que la versión anterior pagaba un inicio de sesión y la paginada podía pagar hasta siete, con TLS, inicio de sesión y, cuando aplica, obtención del token de Entra ID. Tras desplegar y medir, la confirmación requiere repetir las mediciones en Azure en condiciones comparables.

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

- `tests/Comicteca.Tests/LecturaEnUnaConexionTests.cs`: cuatro pruebas con SQLite y `Pooling=False`. Comparten con `TransaccionesEnUnaConexionTests.cs` los contadores de `PresupuestoDeConexiones.cs`; comprueban que el listado, el detalle, la búsqueda por código y la búsqueda de la Biblioteca —incluidos el código inexistente y el código existente con un filtro que deja la página vacía— abren y cierran una sola conexión con varias consultas, que las lecturas de una consulta abren y cierran una e informan de un solo comando, y que la conexión se cierra si la lectura falla o se cancela. `TransaccionesEnUnaConexionTests.cs` añade cuatro pruebas de importación, alta, edición, baja, conciliación y alta de tomo desde ficha con una conexión y una transacción explícita que confirman o revierten, y deja fuera los cuatro métodos de `EfSerieWriter` sin transacción explícita.
- `dotnet build Comicteca.slnx -c Release -warnaserror`: sin avisos ni errores.
- `dotnet test Comicteca.slnx -c Release --no-build`: **407 pruebas .NET correctas** en el árbol de trabajo del 25 de diciembre (338 de la API y el dominio, 69 del contrato compartido).
- `dotnet format Comicteca.slnx --verify-no-changes --no-restore`: sin cambios.
- `gitleaks detect --source . --redact --verbose --exit-code 2`: sin hallazgos en 142 commits.

La comparación de tiempos local y de Azure está en el [ADR 0017](../docs/adr/0017-listado-paginado-en-la-api.md).

## Medida en Azure (25 de diciembre de 2026)

La corrección se desplegó el mismo día en la revisión `ca-comicteca-dev-eus2-ynl2xg--manual-fc7929e-1` con la imagen firmada `ghcr.io/lanuzalorenzo/comicteca-api@sha256:75f8fb9f96c382eea84951e9cf13daecfb4f76befd60bb8a9972d63efde9ef46`, el digest de `fc7929e`, preservando `Pooling=False`, `minReplicas: 0`, `maxReplicas: 1` y `Single`. El trabajo automático `deploy-api` falló su primer run por el límite de 54 caracteres del nombre de revisión, así que la medida se hizo sobre la revisión manual con el mismo digest firmado. El sufijo se corrigió en el PR #104 y el run 51850200762 de `main` desplegó la imagen de `6d564ef` en la revisión `ca-comicteca-dev-eus2-ynl2xg--api-6d564ef-50200762-1` con `/health` `Healthy`; la medida no se repitió sobre esa revisión y el camino de rollback no se ha ejercitado.

Se midió en solo lectura con un token de cliente público, tras calentar la réplica y descartar la primera petición:

- Páginas 1 y 2 con `porPagina=24`: 16 peticiones alternas respondieron 200 en 1,69–4,44 s en total y hasta el primer byte, mediana 2,23 s. Ambas páginas son distintas y traen 24 series; no se publican recuentos de la colección ni tamaño de respuesta.
- Una serie concreta (`GET /api/series/{id}`): 1,38–1,95 s en cinco peticiones, mediana 1,48 s.
- `/health`: 0,83–1,61 s en tres muestras.

Frente a los 2,74–3,81 s del 21 de diciembre, la mediana de las páginas baja, pero la horquilla se solapa y no hay un A/B en el mismo momento; la medida no permite cerrar la atribución a las conexiones repetidas. Las páginas y la serie siguen por encima del segundo; `/health` también subió frente a los 0,34–0,67 s del 21 de diciembre, lo que apunta a latencia general incluso sin leer la base. El arranque en frío no se midió en esta tanda.

## Qué sigue pendiente

- **Lentitud general de lectura.** El propietario observa que todas las páginas de carga de datos van lentas, incluida la carga de una serie; la medida del 25 de diciembre cuantifica páginas en mediana de 2,23 s y una serie en 1,48 s. Hay que añadir telemetría o métricas por consulta y hacer una comparación controlada antes de dar por cerrada la atribución o tocar más código; hoy el despliegue no tiene Application Insights.
- **Despliegue automático.** El primer run de `deploy-api` falló por el límite de 54 caracteres del nombre de revisión, aunque la credencial OIDC ya estaba corregida; el sufijo se acortó en el PR #104 y el run 51850200762 de `main` desplegó la revisión `ca-comicteca-dev-eus2-ynl2xg--api-6d564ef-50200762-1` con `/health` `Healthy`. Queda sin ejercitar el camino de rollback.
- **Arranque en frío.** Sus 31,65 s no cambian con esta corrección. Las opciones son asumir el coste de mantener una réplica mínima (`minReplicas: 1`), sacar migraciones y siembra del arranque o aceptar el arranque en frío como contrapartida de la escala a cero. Es una decisión de coste y producto, no un cambio técnico automático.

## Deuda relacionada no corregida

Los métodos de escritura de `EfSerieWriter` que aún no usan transacción explícita (`CrearSerieAsync`, `BorrarSerieAsync`, `AgregarTomoAsync` y `BorrarTomoAsync`) encadenan comprobaciones y `SaveChanges` con aperturas implícitas de conexión. Quedan fuera de esta corrección, centrada en el listado y en las lecturas de Biblioteca; la regla para futuras lecturas de varias consultas está en `AGENTS.md` §Arquitectura.
