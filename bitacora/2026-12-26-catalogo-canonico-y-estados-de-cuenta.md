# 26 de diciembre de 2026 — Catálogo local y estados de cuenta Tengo y Leído

Entrada ligada al [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md), que consolida los ADR 0015, 0018, 0019 y 0021, y a la tabla de [capacidades](../docs/capacidades.md). Recoge el primer lote del modelo de catálogo local como caché y estados de cuenta personales.

## Qué cambia

- **Dos planos separados.** El Catálogo es la Biblioteca canónica de colecciones, obras y fichas, mantenida solo desde administración. La cuenta ya no crea ni modifica fichas, series ni tomos: solo asocia fichas existentes con `Tengo` y `Leído` independientes, guardados en `AsociacionCuenta` por `(CuentaId, FichaBibliotecaId)`. Se permite `Leído` sin `Tengo`, y quitar las dos marcas borra la asociación sin tocar el Catálogo.
- **Rutas retiradas.** Responden 404 con sesión `GET/POST/DELETE /api/series`, `GET/POST/DELETE /api/series/{id}` y sus tomos, `GET /api/tomos/por-codigo/{codigo}` y `POST /api/biblioteca/fichas/{id}/coleccion`. La API nueva expone `GET /api/mi-coleccion`, `GET /api/mi-coleccion/{obraId}?editorial=`, `GET /api/catalogo/por-codigo/{codigo}` y `PUT /api/cuenta/fichas/{id}/estado`; el mantenimiento del Catálogo sigue en `/api/biblioteca`.
- **Migración sin inventar lecturas.** La migración `AsociacionesCuenta` crea la tabla e inserta una asociación con `Tengo = true` y `Leido = false` por cada `FichaBibliotecaId` distinto de `Tomos`, bajo el marcador `cuenta-migrada`; al arrancar, la API reclama esas filas a la cuenta permitida en una transacción y descarta el duplicado si ya existía. La cuarentena y las filas no conciliadas se conservan. Las migraciones se generan para SQLite y SQL Server.
- **Conciliación.** Además de enlazar coincidencias en el puente transitorio `Serie`/`Tomo`, crea o actualiza la `AsociacionCuenta` de la cuenta de la petición con `Tengo = true` y conserva el `Leido` existente. No crea ni modifica fichas del Catálogo.
- **Web y Android en el mismo lote.** La portada es «Mi colección», con búsqueda por EAN/ISBN y escáner visibles de entrada, y el detalle `/obra/{ObraId}?editorial=` ofrece `Tengo` y `Leído` por ficha. El Catálogo queda como pantalla de administración separada, sin «Lo tengo» ni alta libre. La e2e Android se reescribió para el flujo nuevo.
- **Auditoría y observabilidad.** El interceptor anota `alta-asociacion`, `cambio-asociacion` y `baja-asociacion` con la cuenta del token; la siembra y la reclamación quedan con origen `sistema` y cuenta nula. El evento 124 `EstadoDeCuentaGuardado` registra solo `ficha.id` en el alcance, sin carga.
- **Copia y ensayo de base.** Los scripts de copia y restauración cuentan `FichasBiblioteca` y `AsociacionesCuenta` —con tolerancia a copias antiguas— y la prueba de copia SQLite se actualizó a fichas y asociaciones. El ensayo de mínimo privilegio con SQL Server se adaptó al flujo `PUT /api/cuenta/fichas/{id}/estado` y a la auditoría de asociaciones.

## Decisiones que fija

- En este lote el Catálogo es la Biblioteca actual, llamada **Catálogo** en producto; no se crea un segundo catálogo ni se consulta todavía un proveedor externo. La procedencia y la sincronización con fuentes externas quedan aprobadas en el [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) para el lote siguiente.
- Los identificadores de código y JSON van sin tilde (`Leido`); «Tengo» y «Leído» son las etiquetas visibles.
- `Serie` y `Tomo` se conservan temporalmente en el esquema para la migración y la conciliación, con las rutas antiguas retiradas.
- El orden seguro en Azure SQL es aplicar primero Biblioteca y Cuarentena, conciliar la colección real y solo entonces aplicar `AsociacionesCuenta`.

El detalle, las alternativas y los límites están en el [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md).

## Evidencia local (26 de diciembre de 2026)

- **Build y formato:** `dotnet build Comicteca.slnx -c Release -warnaserror` y `dotnet format Comicteca.slnx --verify-no-changes --no-restore` sin errores ni avisos.
- **Suite .NET:** 382 pruebas en verde en Release: 314 de `Comicteca.Tests` —incluidas `MiColeccionApiTests`, `AsociacionCuentaTests`, `AuditoriaApiTests`, `ObservabilidadTests`, `CopiaSqliteTests` y las pruebas de migración y contrato— y 68 de `Comicteca.Client.Tests`.
- **Núcleo Android:** 214 pruebas de `tests/Comicteca.App.Tests` en verde en Linux; `tests/e2e/android/prueba-android.js` está reescrito y pasa `node --check`, pero no se ha ejecutado ni compilado el APK nuevo en este entorno por falta de SDK y JDK de Android.
- **E2E web:** 175 comprobaciones en verde contra la pila local aislada con el emisor OIDC de prueba, incluidas la portada «Mi colección», la búsqueda y el escáner visibles de entrada, los estados `Tengo`/`Leído`, el detalle de obra, el Catálogo sin «Lo tengo» ni alta libre y la cuarentena. `tests/e2e/prueba-privacidad.js` cierra con 25 comprobaciones.
- **Migraciones:** `AsociacionesCuenta` probada en SQLite y el script de SQL Server comprobado por pruebas; pendiente de aplicar en Azure SQL.
- **Scripts:** `scripts/comicteca-copia`, `scripts/comicteca-restaura` y `scripts/comicteca-bd` adaptados; el ensayo con SQL Server en contenedor de `scripts/comicteca-bd` está pendiente de repetir en este entorno.

## Qué sigue pendiente

1. **Procedencia y sincronización externas:** implementar en el mismo ADR 0020 los mapeos externos, adaptadores genéricos por formato, configuración fuera del repositorio, ejecuciones de sincronización, revisión de conflictos y la pantalla de «Fuentes y sincronización»; probarlo con fixtures sintéticos y sin tocar Azure SQL sin autorización.
2. **Azure SQL y colección real:** aplicar con autorización y copia verificada las migraciones pendientes de Biblioteca y Cuarentena, conciliar la colección real y después aplicar `AsociacionesCuenta`; comprobar que no se pierden posesiones ni se inventan lecturas y sin publicar cifras ni nombres.
3. **Retirada física del modelo antiguo:** cuando la migración esté verificada y no queden lectores, retirar las tablas `Series` y `Tomos` y el puente transitorio de la conciliación.
4. **Clientes reales:** compilar el APK nuevo y ejecutar la e2e Android en emulador; probar la cámara en navegador y móvil físicos; repetir el flujo nuevo con la cuenta real tras desplegar.
5. **Cabeceras en contenedor:** validar `tests/e2e/prueba-cabeceras.js` contra la pila con contenedor o el perfil de producción.
6. **Revisión y publicación:** pasar el lote por revisión antes de commitear, abrir la pull request y dejar que el CI y el despliegue automático den su evidencia; el camino de rollback sigue sin ejercitarse.
