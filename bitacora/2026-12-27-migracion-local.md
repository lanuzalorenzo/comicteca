# 27 de diciembre de 2026 — Migración a Docker local y catálogo propio

Entrada ligada al [ADR 0022](../docs/adr/0022-migracion-a-docker-local.md), a [`docs/migracion-local.md`](../docs/migracion-local.md) y a la tabla de [capacidades](../docs/capacidades.md). Cierra la migración de Comicteca a una pila Docker local con clave local, SQLite y catálogo propio; Android queda **Parcial** y la retirada de recursos de Azure quedó **Pendiente** al cierre de esta entrada (se completó el 28 de diciembre de 2026; véase la [entrada del borrado](2026-12-28-borrado-azure.md)). No se publican nombres, cifras ni rutas de la colección real.

## Qué se hizo

- **Autenticación local.** Se retiraron Entra ID, OIDC, MSAL y las variables de sesión de API, web y Android. `Autenticacion:TokenLocal` es ahora la única clave: la API no arranca sin ella, compara su SHA-256 en tiempo constante, emite la cuenta fija `propietario` y deja `/health` anónimo. La web guarda la clave en `localStorage` como `comicteca.clave`; Android la guarda en `SecureStorage` y la envía como `Authorization: Bearer`.
- **Pila local única.** Un solo `compose.yaml` con `api` y `web` (nginx con proxy de `/api/` y `/health`), base SQLite en el volumen `comicteca_datos` y el CSV real montado en solo lectura desde fuera de Git. Se eliminaron las plantillas de producción e imágenes, la carpeta `infra/`, los workflows de publicación y despliegue, los scripts de TLS/SWA/publicación y la publicación del APK.
- **Catálogo propio.** Se retiraron las fuentes externas, la procedencia, sus adaptadores, pantallas, rutas y pruebas. Se conserva el modelo canónico del [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) con Catálogo, Cuenta, «Tengo»/«Leído», búsqueda por EAN/ISBN, mantenimiento, importación CSV, conciliación y cuarentena.
- **Persistencia y telemetría.** Se eliminaron `Comicteca.Infrastructure.SqlServer` y la telemetría de Azure Monitor; queda SQLite con EF Core y trazas/métricas locales de OpenTelemetry.
- **Datos y copias.** La colección real se limpió en una referencia privada fuera de Git y se cargó en una base nueva; la base anterior del volumen local se conservó como copia. `scripts/comicteca-copia`, `scripts/comicteca-restaura` y `scripts/comicteca-probar-restauracion` cubren copia UTC `0600` en carpeta `0700`, restauración con confirmación y prueba en volumen limpio con integridad, recuentos y huellas SHA-256 por tabla.
- **Documentación y pruebas.** Se reescribieron README, AGENTS, `DESIGN.md` y las guías de `docs/`; se sustituyeron los ADR obsoletos por el ADR 0022 y se adaptaron las e2e web, privacidad, cabeceras, Android y rendimiento a la clave local y al HTTP local.

## Resultado observado

- **Compilación y formato:** `dotnet build Comicteca.slnx -c Release -warnaserror` sin avisos ni errores y `dotnet format --verify-no-changes` limpio el 27 de diciembre de 2026.
- **Pruebas .NET:** 300 de API/dominio, 68 del contrato compartido y 216 del núcleo Android en verde; `scripts/medir-rendimiento.py --autoprueba` correcta.
- **Pila Docker:** `api` y `web` sanas con el CSV real montado; `/health` anónimo en API y a través de nginx; 401 sin clave o con clave incorrecta; 200 con `Bearer` y `/api/mi-coleccion` a través de nginx.
- **Web:** 169 comprobaciones de `prueba-web.js` en verde y 1 observada (la API no revoca una clave copiada tras cerrar sesión), 27 de privacidad y 43 de cabeceras contra nginx, en pila fresca.
- **Copia y restauración:** copia con permisos `0600` en carpeta `0700`, integridad correcta y restauración en volumen limpio con todas las tablas coincidentes; `comicteca-restaura` ejecutada y pila sana después.
- **Secretos:** Gitleaks sobre el árbol fuente sin hallazgos; el diff completo se revisa antes del commit.
- **Android:** núcleo en verde y APK Release compilado; e2e adaptada a la clave local pendiente de repetir en emulador API 35.

## Qué sigue pendiente

1. **Recursos de Azure:** el borrado del grupo de recursos con Static Web Apps, Container Apps, Azure SQL y Log Analytics quedó pendiente de ejecución autenticada el 27 de diciembre; se completó el 28 de diciembre de 2026 ([entrada](2026-12-28-borrado-azure.md)).
2. **Conciliación real:** cargar la colección real no es conciliarla; la conciliación y la retirada física de las tablas heredadas `Series` y `Tomos` siguen pendientes.
3. **Clientes:** repetir la e2e Android tras la migración, probar móvil físico, tableta, cámara real, Safari y lector de pantalla.
4. **Novedades:** la fase 4 sigue en diseño sin fuentes externas integradas.
