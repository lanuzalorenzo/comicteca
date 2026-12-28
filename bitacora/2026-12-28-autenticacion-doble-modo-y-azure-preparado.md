# 28 de diciembre de 2026 — Autenticación de doble modo y Azure preparado, sin desplegar

Entrada ligada al [ADR 0023](../docs/adr/0023-autenticacion-doble-modo-y-azure-preparado.md), a [`docs/capacidades.md`](../docs/capacidades.md) y a la [bitácora de la retirada](2026-12-28-borrado-azure.md). Mantiene la instalación diaria en Docker local con SQLite y clave local, añade el modo `EntraId` por configuración y recupera el código de Azure como preparado, sin recursos ni tenant en uso.

## Qué se hizo

- **Autenticación por configuración:** `Autenticacion:Modo` admite `Local` (por defecto) o `EntraId`. La API falla al arrancar si falta configuración del modo o el modo es desconocido; en `EntraId` valida JWT, `oid` permitido y opcionalmente `azp` de `ClientesPermitidos`, y rechaza la clave heredada `ClientePermitido`. Web y Android usan MSAL con PKCE en `EntraId` y conservan la clave local en `Local`.
- **Proveedor SQL Server opcional:** `Datos:Proveedor` elige SQLite o SQL Server; con SQL Server exige cadena de migraciones separada, cifrado y agrupación desactivada. La cadena de migraciones de `Comicteca.Infrastructure.SqlServer` queda alineada con el modelo actual.
- **Azure preparado:** Bicep, `compose.prod.yaml`, `compose.imagen.yaml`, perfiles de nginx, scripts de sesión/base/TLS/SWA/humo y workflows manuales `container-publish.yml` y `swa.yml`. Los workflows solo despliegan con `workflow_dispatch` sobre `main` y entorno aprobado; un push no publica ni despliega. El CI compila Bicep sin avisos y escanea IaC e imágenes con Trivy.
- **Documentación y amenaza:** ADR 0023, runbook de [`docs/entra-id.md`](../docs/entra-id.md), costes de observabilidad, modelo de amenaza, capacidades, plan y guías de pruebas y Android actualizados con el estado real.

## Resultado observado

- `dotnet build Comicteca.slnx -c Release -warnaserror` sin avisos; `dotnet format --verify-no-changes` limpio.
- Pruebas .NET: `Comicteca.Tests` 357 en verde, `Comicteca.Client.Tests` 69 y `Comicteca.App.Tests` 261, estas últimas sin emulador.
- e2e web en Chromium: modo `Local` con 171 comprobaciones en verde y 1 observada; modo `EntraId` contra emisor OIDC local con HTTPS efímero en verde.
- Gitleaks sobre 186 commits sin hallazgos.
- Comprobaciones de publicación e infraestructura en local: web vacía y con valores, fallo por clave ausente y por `ExigirSesion=true`, `comprobar-web-publicada.sh`, `preparar-swa.py`, `medir-rendimiento.py`, `humo-api-publicada.sh` y `comprobar-nombres-iac.py` en verde; Bicep compila sin avisos.
- SQL Server 2025 en un contenedor desechable: `scripts/comicteca-bd` validó en local `Encrypt=Strict`, TLS con certificado propio, migraciones con `comicteca_migra`, escritura de la API con `comicteca_app` y denegaciones sobre `__EFMigrationsHistory` y `Auditoria`.
- Cabeceras del perfil de producción: `nginx -t` en un contenedor local y una sola cabecera de seguridad en `/`, `/_framework/`, `/api/`, `/health` y la redirección HTTP, sin versión de nginx expuesta.
- No se creó ningún recurso de Azure ni se ejecutó ningún workflow de publicación. No hay tenant, presupuesto ni entornos `api`/`swa` configurados.

## Límites

- El modo `EntraId` no se ha probado contra un tenant real.
- El APK Android no se pudo compilar en el equipo local por falta de Android SDK/JDK; el núcleo pasa sus pruebas y el CI lo compila. Faltan la e2e en emulador, el móvil físico, la tableta, la cámara real y MSAL real.
- SQL Server solo se validó en un contenedor desechable local con `scripts/comicteca-bd` (SQL Server 2025, `Encrypt=Strict`, dos identidades); no hay Azure SQL desplegado, prueba en CI ni copia/restauración de SQL Server probada.
- Las tablas heredadas `Series` y `Tomos` siguen pendientes de retirada física y la conciliación de la colección real sigue abierta.
