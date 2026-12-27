# Decisiones de arquitectura

Aquí guardo las decisiones que van a durar: qué elegí, qué otras opciones tenía y qué gano y pierdo con cada una. No es un diario. Si una decisión cambia, reescribo el documento y el motivo queda en el commit.

| Decisión | Estado |
|---|---|
| [Capas, EF Core y SQLite](0001-capas-y-persistencia.md) | Aceptada |
| [Blazor WebAssembly con API separada](0002-frontend-wasm-y-api-separada.md) | Aceptada |
| [Por qué la API va en un contenedor y el aviso en Functions](0003-hospedaje-de-la-api.md) | Aceptada |
| [Consumir los controles compartidos, no extraer paquetes](0004-controles-compartidos.md) | Aceptada (implementada; CI verde y Compose validado en local) |
| [Compilación y paquetes centralizados](0005-compilacion-y-paquetes-centralizados.md) | Aceptada |
| [La autenticación no se apaga nunca](0006-autenticacion-siempre.md) | Aceptada (implementada; CI en verde el 14 de noviembre de 2026) |
| [De dónde salen los valores de sesión en el despliegue](0007-valores-de-sesion-en-el-despliegue.md) | Aceptada (implementada en el publish; desplegada el 2026-11-28) |
| [Política de versiones de la plataforma](0008-politica-de-versiones.md) | Aceptada (SDK fijado en `global.json`; sin migración ejecutada) |
| [La base con dos identidades](0009-dos-identidades-en-la-base.md) | Aceptada (validada con SQL Server en contenedor y en Azure SQL el 2026-11-28) |
| [Quién llama y con qué: la identidad del servicio y la del usuario](0010-quien-llama-y-con-que.md) | Aceptada (implementada y validada en Azure SQL el 2026-11-28) |
| [Rastro de cada escritura y copia que se puede restaurar](0011-auditoria-y-respaldo.md) | Aceptada (implementada y probada en local; en Azure SQL, validada el 2026-11-28 y la copia automática restaurada el 2026-11-29) |
| [Publicar las imágenes con SBOM y firma](0012-publicacion-de-imagenes.md) | Aceptada (validada con el run 45436507329 del 24 de noviembre de 2026; desplegada el 2026-11-28) |
| [Cliente Android con MAUI, contrato compartido y distribución privada](0013-cliente-android.md) | Aceptada (implementada; CI de Android en verde; APK instalado en el emulador el 2026-11-28; cliente en Parcial) |
| [Consultas sin seguimiento y escrituras con seguimiento](0014-consultas-sin-seguimiento.md) | Aceptada (implementada y verificada en local el 2026-12-12) |
| [Capas y DDD pragmático para la colección](0016-capas-y-ddd.md) | Aceptada |
| [Listado paginado y filtrado en la API](0017-listado-paginado-en-la-api.md) | Aceptada (implementada, verificada en local y medida en Azure el 21 de diciembre de 2026; corrección de las conexiones desplegada y medida en Azure el 25 de diciembre de 2026 en la revisión `manual-fc7929e-1`; abiertos el arranque en frío y el desglose por consulta) |
| [Catálogo en caché, identificación por EAN/ISBN y estados de cuenta](0020-catalogo-canonico-y-estados-de-cuenta.md) | Aceptada (consolida los ADR 0015, 0018, 0019 y 0021; modelo completo implementado y validado en local el 2026-12-27: 458 pruebas .NET, 245 del núcleo Android, 184 comprobaciones e2e web el 27 de diciembre, 25 comprobaciones de privacidad el 27 de diciembre de 2026 y 84 comprobaciones e2e Android en emulador el 27 de diciembre; migraciones y recuperación de la colección real verificadas en Azure SQL el 27 de diciembre de 2026; **Parcial** hasta conciliar la colección real, probar fuentes reales configuradas fuera del repositorio, clientes y cámara reales) |

Los números 0015, 0018, 0019 y 0021 se consolidaron en el ADR 0020 el 26 de diciembre de 2026 para no mantener una decisión distinta por cada ajuste del Catálogo y de la cuenta.
