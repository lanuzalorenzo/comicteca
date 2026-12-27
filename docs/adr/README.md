# Decisiones de arquitectura

Aquí guardo las decisiones que van a durar: qué elegí, qué otras opciones tenía y qué gano y pierdo con cada una. No es un diario. Si una decisión cambia, se crea un ADR nuevo que la sustituye —total o en parte— y el anterior queda marcado como `Sustituida` con su motivo y alternativas.

| Decisión | Estado |
|---|---|
| [Capas, EF Core y SQLite](0001-capas-y-persistencia.md) | Aceptada |
| [Blazor WebAssembly con API separada](0002-frontend-wasm-y-api-separada.md) | Aceptada |
| [Por qué la API va en un contenedor y el aviso en Functions](0003-hospedaje-de-la-api.md) | Aceptada |
| [Consumir los controles compartidos, no extraer paquetes](0004-controles-compartidos.md) | Aceptada |
| [Compilación y paquetes centralizados](0005-compilacion-y-paquetes-centralizados.md) | Aceptada |
| [La autenticación no se apaga nunca](0006-autenticacion-siempre.md) | Aceptada |
| [De dónde salen los valores de sesión en el despliegue](0007-valores-de-sesion-en-el-despliegue.md) | Aceptada |
| [Política de versiones de la plataforma](0008-politica-de-versiones.md) | Aceptada |
| [La base con dos identidades](0009-dos-identidades-en-la-base.md) | Aceptada |
| [Quién llama y con qué: la identidad del servicio y la del usuario](0010-quien-llama-y-con-que.md) | Aceptada |
| [Rastro de cada escritura y copia que se puede restaurar](0011-auditoria-y-respaldo.md) | Aceptada |
| [Publicar las imágenes con SBOM y firma](0012-publicacion-de-imagenes.md) | Aceptada |
| [Cliente Android con MAUI, contrato compartido y distribución privada](0013-cliente-android.md) | Sustituida en parte por la [0020](0020-catalogo-canonico-y-estados-de-cuenta.md) |
| [Consultas sin seguimiento y escrituras con seguimiento](0014-consultas-sin-seguimiento.md) | Aceptada |
| [Capas y DDD pragmático para la colección](0016-capas-y-ddd.md) | Aceptada |
| [Listado paginado y filtrado en la API](0017-listado-paginado-en-la-api.md) | Aceptada |
| [Catálogo en caché, identificación por EAN/ISBN y estados de cuenta](0020-catalogo-canonico-y-estados-de-cuenta.md) | Aceptada |

Los números 0015, 0018, 0019 y 0021 se consolidaron en el ADR 0020 el 26 de diciembre de 2026 para no mantener una decisión distinta por cada ajuste del Catálogo y de la cuenta.
