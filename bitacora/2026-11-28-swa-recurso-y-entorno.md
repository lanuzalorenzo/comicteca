# 28 de noviembre de 2026 — Comicteca publicada en Static Web Apps con la API en Container Apps

Entrada ligada al [ADR 0003](../docs/adr/0003-hospedaje-de-la-api.md), a [`infra/README.md`](../infra/README.md) y a la tabla de [capacidades](../docs/capacidades.md). El motivo de cada cambio va en el commit; aquí queda lo que se vio funcionar.

## Resultado observado

- La pila de la fase 2 vive en `rg-comicteca-dev`, en la suscripción de pago por uso del propietario. La Static Web App `stapp-comicteca-dev-eus2-ynl2xg` sirve `https://proud-river-088fa220f.3.azurestaticapps.net` y la API responde en `https://ca-comicteca-dev-eus2-ynl2xg.delightfulriver-5251b26a.eastus2.azurecontainerapps.io`.
- La web se publicó con `SWA (manual)` y `/appsettings.json` sirve `ApiBaseUrl` con el origen de la API. Esta entrada daba por puesta la aprobación del entorno `swa`; la [medición del 30 de noviembre](2026-11-30-proteccion-swa.md) lo encontró sin reglas de protección. `comprobar-swa.sh` mide **19 comprobaciones, 0 fallos** sobre la dirección publicada: cabeceras, CSP con el origen de la API, hash del script en línea, fallback de Blazor y `/_framework/`.
- La API está **Healthy**: `/health` responde 200, `/api/series` sin token responde 401 y el preflight de CORS desde el origen de SWA responde 204 con `Access-Control-Allow-Origin`.
- La base de Azure SQL tiene **20 series, 65 tomos y 2 migraciones** aplicadas. Los usuarios son la identidad de la API (`db_datareader`/`db_datawriter`) y una identidad aparte para migrar (`db_owner`); `DELETE` y `UPDATE` sobre `dbo.Auditoria` están denegados a la de la aplicación.
- El registro `Comicteca Web` recibió las dos URI de retorno del host de SWA.

## Lo que costó y cómo se resolvió

- `Microsoft.Web/staticSites` no existe en `spaincentral`; el recurso quedó en `eastus2`.
- La suscripción admite **un solo entorno de Container Apps**. Se borró el que ocupaba el cupo y su aplicación, con autorización del propietario; el entorno de Comicteca está en `eastus2`.
- `eastus2` no acepta servidores SQL nuevos y la oferta gratuita no estaba disponible en `spaincentral`; el servidor y la base quedaron en `centralus`.
- `main.bicep` llevaba el punto duplicado en la cadena (`…ynl2xg..database.windows.net`) porque `environment().suffixes.sqlServerHostname` ya lo incluye. Corregido en las dos cadenas.
- Se añadió una segunda identidad para las migraciones y su cadena, y el servidor pasó a `publicNetworkAccess: Enabled` con la regla de servicios de Azure: sin coste, con Entra ID obligatorio y sin contraseñas.

## Importación de la colección real (mismo día)

- La base de Azure SQL se cargó el 2026-11-28 con la colección real del propietario, por la API y con su sesión, no por SQL. Antes se borró el conjunto de demostración y al final se comprobó el recuento contra el origen.
- Las cifras no se publican y el CSV real no está en el repositorio: vive fuera de Git, igual que el registro de la importación. El conjunto inventado sigue siendo el único versionado y el que usan las pruebas.

## Qué queda abierto

- La prueba de sesión real: entrar con la cuenta permitida desde la dirección publicada y listar, dar de alta y dar de baja una serie. La colección ya está cargada; falta la interfaz con la cuenta real. Es el único paso que no se puede automatizar sin las credenciales del propietario.
- La factura del mes: el presupuesto de 1 € está creado; hay que comprobar al cierre del periodo que el consumo queda en 0 €.
- El cliente Android: en **Diseño**, en la rama `android`, con su propio ADR y su distribución privada.
- Si el presupuesto lo permite, sustituir la regla de servicios de Azure por un punto de conexión privado.
