# Decisiones de arquitectura

Aquí guardo las decisiones que van a durar: qué elegí, qué otras opciones tenía y qué gano y pierdo con cada una. No es un diario. Si una decisión cambia, se crea un ADR nuevo que la sustituye —total o en parte— y el anterior conserva el estado `Aceptada` con la sustitución anotada en la cabecera y en este índice.

| Decisión | Estado |
|---|---|
| [Capas, EF Core y SQLite](0001-capas-y-persistencia.md) | Aceptada |
| [Blazor WebAssembly con API separada](0002-frontend-wasm-y-api-separada.md) | Aceptada |
| [Hospedaje local con Docker Compose](0003-hospedaje-de-la-api.md) | Aceptada (pila local diaria; Azure preparado y sin desplegar) |
| [Consumir los controles compartidos, no extraer paquetes](0004-controles-compartidos.md) | Aceptada |
| [Compilación y paquetes centralizados](0005-compilacion-y-paquetes-centralizados.md) | Aceptada |
| [La autenticación no se apaga nunca (clave local)](0006-autenticacion-siempre.md) | Aceptada (revisada por la 0023) |
| [De dónde salen los valores de sesión en la web publicada](0007-valores-de-sesion-en-el-despliegue.md) | Aceptada |
| [Política de versiones de la plataforma](0008-politica-de-versiones.md) | Aceptada |
| [La base con dos identidades: el esquema no lo cambia el servicio](0009-dos-identidades-en-la-base.md) | Aceptada (SQLite por defecto; SQL Server preparado) |
| [Quién llama y con qué: identidad del servicio y del usuario](0010-quien-llama-y-con-que.md) | Aceptada (preparada; sin Azure desplegado) |
| [Rastro de cada escritura y copia que se puede restaurar](0011-auditoria-y-respaldo.md) | Aceptada |
| [Publicación de imágenes: digest, SBOM y firma](0012-publicacion-de-imagenes.md) | Aceptada (preparada; sin publicación automática) |
| [Cliente Android con MAUI y contrato compartido](0013-cliente-android.md) | Aceptada (sustituida en parte por la [0020](0020-catalogo-canonico-y-estados-de-cuenta.md)) |
| [Consultas sin seguimiento y escrituras con seguimiento](0014-consultas-sin-seguimiento.md) | Aceptada |
| [Capas y DDD pragmático para la colección](0016-capas-y-ddd.md) | Aceptada |
| [Listado paginado y filtrado en la API](0017-listado-paginado-en-la-api.md) | Aceptada |
| [Catálogo propio, identificación por EAN/ISBN y estados de cuenta](0020-catalogo-canonico-y-estados-de-cuenta.md) | Aceptada |
| [Migración a Docker local, clave local y catálogo propio](0022-migracion-a-docker-local.md) | Aceptada (sustituida en parte por la [0023](0023-autenticacion-doble-modo-y-azure-preparado.md)) |
| [Autenticación de doble modo y Azure preparado, sin desplegar](0023-autenticacion-doble-modo-y-azure-preparado.md) | Aceptada (implementada y probada en local; Azure preparado y sin desplegar) |

Los números 0015, 0018, 0019 y 0021 se consolidaron en el ADR 0020 el 26 de diciembre de 2026.
