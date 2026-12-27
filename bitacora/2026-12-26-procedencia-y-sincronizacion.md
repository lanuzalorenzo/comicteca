# 26 de diciembre de 2026 — Procedencia, fuentes externas y sincronización del Catálogo

Entrada ligada al [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) y a la tabla de [capacidades](../docs/capacidades.md). Cierra el segundo lote del modelo de catálogo en caché: completa en local la procedencia externa, los adaptadores genéricos, la sincronización transaccional, los conflictos y los mapeos.

## Qué cambia

- **Procedencia en el dominio.** `FuenteCatalogo`, `MapeoExterno`, `CorreccionLocal`, `EjecucionSincronizacion` y `ConflictoSincronizacion` guardan la procedencia externa, los campos corregidos en local y el estado de cada conflicto. El mantenimiento del Catálogo marca `CorreccionLocal` al crear, editar o importar y retira mapeos y corrección al borrar una ficha.
- **Configuración fuera del repositorio.** Las fuentes se declaran en `FuentesExternas:Fuentes` (`appsettings.Local.json` ignorado, variables `FuentesExternas__...` o secretos) con alias, formato, URL, campos, ritmo, tamaño máximo y token; el repositorio solo versiona alias, adaptadores genéricos por formato (`api-json`, `feed-json`, `sitemap-producto`, `calendario-html`) y pruebas con fixtures sintéticos. La API no devuelve la URL de configuración de la fuente, su token ni sus selectores; `GET /api/fuentes` solo expone alias, formato, estado y recuentos, y la procedencia y los conflictos incluyen `UrlOrigen`, el enlace del ítem en la fuente.
- **Descargador y adaptadores.** `HttpDescargadorFuente` solo admite `http`/`https`, no sigue redirecciones, no usa cookies, aplica tiempos máximos, respeta `robots.txt` hasta 256 KB, limita el ritmo por host y el tamaño, envía el token solo al mismo host y no expone URL, token ni cuerpo en los errores.
- **Sincronización transaccional.** Descarga y análisis fuera de la transacción; cada fuente se aplica entera en una transacción. Empareja por mapeo externo, EAN/ISBN o candidatos por editorial, colección, número y título, propone cambios de edición o código, convierte en conflicto las sobrescrituras de una corrección local sin tocar el dato local, marca mapeos obsoletos y conserva asociaciones y correcciones.
- **API y revisión de conflictos.** Veintiuna rutas en total: nuevas `GET /api/fuentes`, `POST /api/fuentes/sincronizar`, `GET /api/fuentes/ejecuciones`, `GET /api/fuentes/conflictos`, `POST /api/fuentes/conflictos/{id}/resolver` (`aplicar`, `descartar`, `vincular`, `crear`), `DELETE /api/fuentes/mapeos/{id}` y `GET /api/biblioteca/fichas/{id}/procedencia`. Campos extra se rechazan en `errors.campos`, los códigos de estado y de error son estrictos y los conflictos resueltos o con choque responden 409.
- **Migraciones.** `ProcedenciaExternas` en SQLite (`20261226185643`) y SQL Server (`20261226185642`) crea fuentes, mapeos, correcciones, ejecuciones y conflictos con sus índices y claves ajenas.
- **Web y Android en el mismo lote.** El contrato compartido añade `Comicteca.Client/Fuentes.cs`; web (`/biblioteca`) y Android (`BibliotecaPage.xaml` y `BibliotecaViewModel`) muestran fuentes, sincronización, ejecuciones, conflictos, resolución, mapeos y procedencia con los mismos textos y reglas.

## Decisiones que fija

- Una sola decisión en el ADR 0020 consolidado: no se crean ADR nuevos por cada ajuste del catálogo, la identificación o la cuenta.
- Las fuentes concretas, sus URL, selectores, identificadores y credenciales no se versionan; el repo solo tiene configuración para alias y adaptadores genéricos.
- El estado del modelo completo es **Parcial** hasta aplicar las migraciones en Azure SQL, probar fuentes reales configuradas fuera del repositorio y validar los clientes y la cámara en dispositivos reales.

## Evidencia local (26 de diciembre de 2026)

- **Build y formato:** `dotnet build Comicteca.slnx -c Release -warnaserror` y `dotnet format Comicteca.slnx --verify-no-changes --no-restore` sin errores ni avisos.
- **Suite .NET:** 441 pruebas en verde en Release: 370 de `Comicteca.Tests` —incluidas `ProcedenciaTests` (9), `AdaptersFuenteTests` (15), `SincronizacionSqliteTests` (19), `FuentesApiTests` (7), `ContratoDeFuentesTests` (3) y `EsquemaBibliotecaTests` (16)— y 71 de `Comicteca.Client.Tests` —incluidas `FuentesTests` (3)—.
- **Núcleo Android:** 237 pruebas de `tests/Comicteca.App.Tests` en verde en Linux; la UI de fuentes en XAML no se ha compilado ni la e2e Android reescrita se ha ejecutado en este entorno por falta de SDK y JDK de Android.
- **E2E web y privacidad:** las 175 comprobaciones e2e web y 25 de privacidad son de la pasada anterior del mismo día, antes de la UI de fuentes y conflictos, y no se han repetido.
- **Secretos:** `gitleaks detect --source . --redact --verbose --exit-code 2` sin hallazgos y sin restos de fuentes privadas en archivos versionados.

## Qué sigue pendiente

1. **Azure SQL y colección real:** aplicar con autorización y copia verificada las migraciones de Biblioteca, Cuarentena, `AsociacionesCuenta` y `ProcedenciaExternas`, conciliar la colección real y comprobar que no se pierden posesiones ni se inventan lecturas, sin publicar cifras ni nombres.
2. **Fuentes reales:** configurar fuera del repositorio las fuentes reales y probar su descarga, sincronización y conflictos sin versionar URL, selectores ni tokens.
3. **Clientes reales:** compilar el APK con la UI nueva y ejecutar la e2e Android en emulador; validar la UI de fuentes y la cámara en navegador y móvil físicos.
4. **Retirada física del modelo antiguo:** cuando la migración esté verificada y no queden lectores, retirar las tablas `Series` y `Tomos`.
5. **Cabeceras y despliegue:** validar `tests/e2e/prueba-cabeceras.js` contra contenedor o perfil de producción, revisar el lote, abrir la pull request y ejercitar el camino de rollback, que sigue sin probarse.
