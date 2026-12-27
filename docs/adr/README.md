# Decisiones de arquitectura

Aquí guardo las decisiones que van a durar: qué elegí, qué otras opciones tenía y qué gano y pierdo con cada una. No es un diario. Si una decisión cambia, se crea un ADR nuevo que la sustituye —total o en parte— y el anterior queda marcado como `Sustituida` con su motivo y alternativas.

| Decisión | Estado |
|---|---|
| [Capas, EF Core y SQLite](0001-capas-y-persistencia.md) | Aceptada |
| [Blazor WebAssembly con API separada](0002-frontend-wasm-y-api-separada.md) | Aceptada |
| [Hospedaje local con Docker Compose](0003-hospedaje-de-la-api.md) | Aceptada (sustituye la decisión anterior de Azure) |
| [Consumir los controles compartidos, no extraer paquetes](0004-controles-compartidos.md) | Aceptada |
| [Compilación y paquetes centralizados](0005-compilacion-y-paquetes-centralizados.md) | Aceptada |
| [La autenticación no se apaga nunca (clave local)](0006-autenticacion-siempre.md) | Aceptada |
| [Política de versiones de la plataforma](0008-politica-de-versiones.md) | Aceptada |
| [Rastro de cada escritura y copia que se puede restaurar](0011-auditoria-y-respaldo.md) | Aceptada |
| [Cliente Android con MAUI y contrato compartido](0013-cliente-android.md) | Sustituida en parte por la [0020](0020-catalogo-canonico-y-estados-de-cuenta.md) |
| [Consultas sin seguimiento y escrituras con seguimiento](0014-consultas-sin-seguimiento.md) | Aceptada |
| [Capas y DDD pragmático para la colección](0016-capas-y-ddd.md) | Aceptada |
| [Listado paginado y filtrado en la API](0017-listado-paginado-en-la-api.md) | Aceptada |
| [Catálogo propio, identificación por EAN/ISBN y estados de cuenta](0020-catalogo-canonico-y-estados-de-cuenta.md) | Aceptada |
| [Migración a Docker local, clave local y catálogo propio](0022-migracion-a-docker-local.md) | Aceptada (retirada de recursos de Azure pendiente de ejecución autenticada) |

Los números 0015, 0018, 0019 y 0021 se consolidaron en el ADR 0020 el 26 de diciembre de 2026. Los ADR 0007, 0009, 0010 y 0012, que describían valores de sesión, identidades separadas en SQL Server y publicación de imágenes en la nube, se retiraron en la migración local del 27 de diciembre de 2026 documentada en el ADR 0022.
