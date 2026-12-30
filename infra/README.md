# Infraestructura preparada para Azure

> **Estado:** Runbook preparado (2026-12-28). Preparada, **no desplegada y no
> ejecutada** tras el borrado de recursos del 28 de diciembre de 2026. La
> instalación diaria de Comicteca es la pila local de [`compose.yaml`](../compose.yaml)
> con clave local y SQLite. La plantilla de Azure, los workflows manuales y los
> scripts de publicación se conservan como código de portfolio y se comprueban
> en el CI sin credenciales de Azure. Los recursos de la fase 2 y el presupuesto
> de la suscripción se borraron el 28 de diciembre de 2026 y no hay ningún
> recurso de Comicteca desplegado.

## Qué contiene

- **`main.bicep`**: grupo de recursos de la fase 2 con Static Web Apps, entorno y
  aplicación de Container Apps, Azure SQL con base gratuita, Log Analytics,
  Application Insights, identidades gestionadas para la aplicación y las
  migraciones, grupo de acción opcional y tres alertas programadas. La API
  declara `Autenticacion__Modo = EntraId`, la audiencia, la cuenta permitida y,
  si se informa el parámetro `clientesPermitidos`, la lista de clientes `azp`
  autorizados. La cadena de la base usa identidad gestionada, sin contraseñas.
- **`presupuesto.bicep`**: presupuesto mensual de suscripción con avisos al
  50 % y 80 % del gasto real y al 100 % de la previsión.
- **`main.parameters.example.json`**: plantilla de parámetros sin valores reales
  del tenant ni de la suscripción.
- **`docker/mssql/preparar.sql`**: prepara el ensayo de SQL Server en contenedor
  con dos identidades, la de migraciones con DDL y la de la aplicación sin DDL.
  Los `DENY` de la aplicación sobre `__EFMigrationsHistory` y `Auditoria` los
  aplica `scripts/comicteca-bd` después de migrar; en Azure SQL el equivalente
  es un paso manual único tras la primera migración:
  `DENY INSERT, UPDATE, DELETE ON dbo.__EFMigrationsHistory TO [usuario_app]` y
  `DENY DELETE, UPDATE ON dbo.Auditoria TO [usuario_app]`.

No quedan recursos de Azure, presupuestos ni credenciales desplegadas. El
registro de la retirada está en
[`docs/migracion-local.md`](../docs/migracion-local.md) y en la
[bitácora del borrado](../bitacora/2026-12-28-borrado-azure.md).

## Cómo se valida sin desplegar

Estas comprobaciones no piden credenciales de Azure y se ejecutan en el CI:

```bash
bicep build infra/main.bicep --outfile /tmp/main.json
python3 scripts/comprobar-nombres-iac.py --autoprueba
python3 scripts/preparar-swa.py --autoprueba
./scripts/humo-api-publicada.sh --autoprueba
python3 scripts/medir-rendimiento.py --autoprueba
```

El CI compila `infra/main.bicep` con Bicep `v0.48.1`, rechaza avisos y escanea
el ARM resultante con Trivy (`azure-arm`). Los nombres de todos los recursos
salen de `nombre(tipo, carga, entorno, región)`; un `name:` literal hace fallar
la comprobación.

## Despliegue manual, solo con autorización

Nada se despliega al fusionar en `main` ni con un push. Los dos workflows de
Azure son manuales, exigen `workflow_dispatch` sobre `main`, comprueban sus
variables antes de gastar nada y usan entornos de GitHub con revisores
obligatorios:

- **`.github/workflows/container-publish.yml`** construye las imágenes en PR o
  en un disparo de rama sin publicar. Solo con `workflow_dispatch` sobre `main`
  publica en GHCR, genera SBOM, firma con keyless, verifica en el mismo run y,
  en un trabajo aparte con el entorno `api`, actualiza Container Apps con el
  digest firmado. El entorno `api` necesita las variables `AZURE_CLIENT_ID`,
  `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `AZURE_RESOURCE_GROUP` y
  `AZURE_CONTAINER_APP`, más una identidad federada de GitHub con permiso sobre
  el recurso. El trabajo `publish` también usa el entorno `api`: la aprobación
  cubre publicar y firmar, no solo desplegar.
- **`.github/workflows/swa.yml`** publica la web en Static Web Apps con
  `workflow_dispatch` sobre `main` y el entorno `swa`. Necesita las variables
  `AUTENTICACION_AUTHORITY`, `AUTENTICACION_CLIENT_ID`, `AUTENTICACION_API_SCOPE`
  y `SWA_API_URL` (un origen `https`; no hay entrada libre para cambiarlo al
  lanzar el run) y el secreto `AZURE_STATIC_WEB_APPS_API_TOKEN`. El despliegue
  usa `SWA_CLI_DEPLOYMENT_TOKEN` por entorno y no en argumentos. Los revisores
  obligatorios de `api` y `swa` se configuran en GitHub; el workflow documenta
  el requisito y no lo puede imponer por sí solo.

### Riesgos residuales aceptados

Son decisiones conscientes del estado preparado, no huecos olvidados:

- **Migraciones dentro de la API.** El contenedor de la API lleva la identidad
  de migraciones y su cadena con DDL mientras migra al arrancar; el usuario de
  las peticiones no tiene DDL. La separación protege del uso, no de la lectura.
  Se cierra si las migraciones pasan a un trabajo aparte.
- **Acceso público de Azure SQL.** `publicNetworkAccess: Enabled` con la regla
  `AllowAzureServices` (`0.0.0.0`) deja entrar a cualquier recurso de Azure. Se
  acota con autenticación solo de Entra ID, TLS 1.2, auditoría y sin
  contraseñas; un punto de conexión privado queda fuera del coste preparado.
- **Clave TLS local del perfil de producción.** `scripts/comicteca-tls` deja la
  clave en `0644` dentro de `.tls/` para que el nginx sin privilegios del
  contenedor pueda leerla. Es un certificado de desarrollo de mkcert, fuera de
  Git; no se usa en un despliegue real.
- **CLI de Static Web Apps.** `swa.yml` descarga `@azure/static-web-apps-cli`
  con versión fijada y `--ignore-scripts`, pero sigue siendo una dependencia npm
  de terceros en el run. El despliegue exige aprobación del entorno `swa` y el
  token va por entorno.
- **Imagen de SQL Server del ensayo.** `scripts/comicteca-bd` usa por defecto
  `mcr.microsoft.com/mssql/server:2025-latest`, una etiqueta mutable que hace
  falta para probar TDS 8.0 (`Encrypt=Strict`) en Linux;
  `COMICTECA_MSSQL_IMAGE` permite fijar una imagen por digest o una versión
  concreta sin editar el script.

El registro de aplicaciones de Entra ID y las variables de cada entorno se
describen en [`docs/entra-id.md`](../docs/entra-id.md). Un despliegue real
exige autorización explícita del propietario y no forma parte del estado
validado de este repositorio.

## Qué queda pendiente

- Desplegar de nuevo, si se decide, con autorización explícita y medir la
  ingesta de Application Insights y el gasto real.
- Ejercitar el rollback de Container Apps y la restauración de Azure SQL en un
  recurso nuevo.
- Fijar las URI de retorno reales del host de Static Web Apps y la lista
  `Autenticacion__ClientesPermitidos` en el despliegue.

El detalle de costes y controles de observabilidad está en
[`docs/costes-observabilidad.md`](../docs/costes-observabilidad.md).
