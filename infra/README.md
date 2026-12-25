# Infraestructura

> **Estado:** Parcial (2026-12-25). La pila de la fase 2 desplegada en
> `rg-comicteca-dev` sigue Validada: Static Web App, Log Analytics, entorno de
> Container Apps, API, identidades, servidor SQL con la base gratuita y
> presupuesto de 1 €. La web está publicada y medida; la sesión real quedó
> probada el 29 de noviembre de 2026, la copia automática de la base se restauró
> y se comprobó ese mismo día, y el gasto medido del mes fue de 0 € de aplicación
> más 0,06 € puntuales atribuidos a la verificación de la copia. **La plantilla
> incluye además Application Insights, el grupo de acción opcional y las tres
> alertas, que no están desplegados**: faltan el despliegue y la primera traza
> real, igual que en [`docs/capacidades.md`](../docs/capacidades.md). Crear o
> cambiar recursos exige autorización explícita del propietario; al fusionar en
> `main` se publica sola la web y se renueva sola la revisión de la API, con el
> primer run validado el 25 de diciembre de 2026 (run 51850200762); el rollback
> sigue sin ejercitarse (**Parcial**); cada workflow admite su propio
> `workflow_dispatch` sobre `main`.
>
> **Evidencia:** el despliegue, la restauración de la copia automática y el gasto
> medido están en [`docs/plan.md`](../docs/plan.md).

Plantillas Bicep de la fase 2.

## Qué crea

| Pieza | Recurso | Oferta |
|---|---|---|
| `logAnalytics` | `Microsoft.OperationalInsights/workspaces` | 30 días de retención |
| `appInsights` | `Microsoft.Insights/components` | Basado en workspace, sobre `logAnalytics` |
| `grupoAccion` | `Microsoft.Insights/actionGroups` | Solo si se pasa `emailAlertas`; sin correo no existe |
| `alerta5xx`, `alertaLatencia`, `alertaFallos` | `Microsoft.Insights/scheduledQueryRules` | Umbrales sobre la tabla `requests` de App Insights |
| `entornoContenedores` | `Microsoft.App/managedEnvironments` | Consumo, logs en Log Analytics |
| `api` | `Microsoft.App/containerApps` | 0,25 vCPU, 0,5 GiB, de 0 a 1 réplica |
| `identidad` | `Microsoft.ManagedIdentity/userAssignedIdentities` | Identidad de la API |
| `servidorSql` | `Microsoft.Sql/servers` | Solo Microsoft Entra ID, sin contraseña |
| `baseSql` | `Microsoft.Sql/servers/databases` | Serverless `GP_S_Gen5_2`, oferta gratuita y auto-pausa |
| `web` | `Microsoft.Web/staticSites` | Plan gratuito |
| `presupuesto` | `Microsoft.Consumption/budgets` | Módulo aparte, en la suscripción |

La API recibe la audiencia, el tenant, la cuenta permitida, el origen de la web
y dos cadenas: la de la aplicación, con `Authentication=Active Directory Default`,
y la de las migraciones, con `Authentication=Active Directory Managed Identity` y
una identidad aparte que recibe el DDL. No hay contraseñas ni claves en los
parámetros. El servidor tiene la red pública abierta solo a servicios de Azure y no
tiene ninguna otra regla de servidor: la de la IP del propietario que se usó para
una consulta puntual se retiró el 30 de noviembre de 2026, así que lo desplegado
coincide con esta plantilla.

La API recibe además `APPLICATIONINSIGHTS_CONNECTION_STRING`, la cadena que genera
el recurso `appInsights`. El exportador de Azure Monitor de la API solo se activa
si la variable llega: sin ella, la API arranca igual y no exporta. Application
Insights está basado en workspace, enlazado al mismo `logAnalytics`, y tiene tres
alertas sobre la tabla `requests`: tasa de 5xx (más del 5 %), latencia p95 (más de
2 s) y peticiones fallidas (más de 5). Las alertas se crean siempre; el grupo de
acción solo se crea si se pasa el parámetro opcional `emailAlertas`. Sin correo,
las alertas se ven en el portal pero no notifican, y no se envía a ninguna
dirección inventada.

## Publicación de la web

El recurso `web` y su origen en `Cors__AllowedOrigins__0` ya están en
`main.bicep`. El workflow `SWA` publica de forma automática en cada fusión a
`main`, con `scripts/preparar-swa.py` y el secreto
`AZURE_STATIC_WEB_APPS_API_TOKEN`. El origen de la API sale de `inputs.api_url`
en el disparo manual o de la variable `SWA_API_URL` en el push. El entorno solo
acepta despliegues desde la rama `main`; la barrera es el ruleset de `main`, no
una aprobación por despliegue. Lleva las
variables `AUTENTICACION_AUTHORITY`,
`AUTENTICACION_CLIENT_ID` y `AUTENTICACION_API_SCOPE`; las dos URI de retorno del
host están en el registro `Comicteca Web`.

**Desplegada el 2026-11-28.** `stapp-comicteca-dev-eus2-ynl2xg` sirve
`https://proud-river-088fa220f.3.azurestaticapps.net` y
`scripts/comprobar-swa.sh` mide 19 comprobaciones, 0 fallos, sobre la dirección
publicada. La API responde en `https://ca-comicteca-dev-eus2-ynl2xg.delightfulriver-5251b26a.eastus2.azurecontainerapps.io`
y la base tiene la colección del propietario migrada (recuento no publicado). Bitácoras
[`2026-11-28-swa-recurso-y-entorno.md`](../bitacora/2026-11-28-swa-recurso-y-entorno.md),
[`2026-11-30-proteccion-swa.md`](../bitacora/2026-11-30-proteccion-swa.md) y
[`2026-11-30-despliegue-automatico.md`](../bitacora/2026-11-30-despliegue-automatico.md).

Regiones, por las restricciones de la suscripción: la web y el cómputo en
`eastus2`; el servidor SQL y la base en `centralus`; las identidades en
`spaincentral`. `main.bicep` ya no usa una sola `location`: tiene `ubicacionWeb`,
`ubicacionContenedores` y `ubicacionSql`.

## Revisión de la API

La imagen de la API se publica en `main` con `container-publish.yml` —firma,
SBOM y atestación— y, tras verificarla, un trabajo separado `deploy-api` del
mismo workflow renueva la revisión del recurso `api` con ese digest. El trabajo
de publicación no lleva el entorno `api` ni variables de Azure; el despliegue
sí, junto con la autenticación OIDC de GitHub contra Azure, sin secretos: una
identidad federada para el entorno `api` de GitHub, cuyo sujeto es
`repo:lanuzalorenzo@39988858/comicteca@1444400528:environment:api`, con el rol `Contributor`
asignado solo al recurso `ca-comicteca-dev-eus2-ynl2xg`. Las variables del
entorno `api` son `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`,
`AZURE_SUBSCRIPTION_ID`, `AZURE_RESOURCE_GROUP` y `AZURE_CONTAINER_APP`. El
entorno solo admite la rama `main`; el despliegue se dispara al fusionar en
`main` y también con `workflow_dispatch` sobre `main`. El digest pasa de
`publish` a `deploy-api` en un artefacto `api-image-<run_id>`.

Cada ejecución usa el sufijo `api-<7 caracteres del SHA>-<últimos 8 dígitos del run_id>-<intento>`
(comprueba que el nombre completo no supera los 54 caracteres de Container Apps),
anota la revisión y la imagen en el resumen del run, comprueba que
`latestRevisionName` coincide con la revisión nueva y sondea `/health` con
reintentos y timeout amplio, porque la Container App escala a cero
(`minReplicas: 0`) y el arranque en frío medido es de unos 32 s. Si falla la
actualización o la verificación, revierte con otro sufijo a la imagen anterior y
comprueba también su `/health`. El primer despliegue automático de `main` quedó
validado el 25 de diciembre de 2026 en el run 51850200762 (`6d564ef`, revisión
`ca-comicteca-dev-eus2-ynl2xg--api-6d564ef-50200762-1`, `/health` `Healthy`);
el rollback no se ha ejercitado y la capacidad sigue **Parcial**.

Si hace falta rehacer el despliegue a mano —por ejemplo, tras una auditoría o
si se cambia la plantilla—, el procedimiento sigue siendo:

```bash
az containerapp update \
  --name ca-comicteca-dev-eus2-ynl2xg \
  --resource-group rg-comicteca-dev \
  --image ghcr.io/lanuzalorenzo/comicteca-api@sha256:<digest> \
  --revision-suffix api-$(date -u +%Y%m%d%H%M)

az containerapp revision list \
  --name ca-comicteca-dev-eus2-ynl2xg \
  --resource-group rg-comicteca-dev \
  --query "[].{nombre:name, imagen:properties.template.containers[0].image, activa:properties.active}" \
  -o table

curl -fsS https://ca-comicteca-dev-eus2-ynl2xg.delightfulriver-5251b26a.eastus2.azurecontainerapps.io/health
```

Se usa el digest, no la etiqueta, para que la revisión quede atada al artefacto
firmado. Cambiar recursos de Azure a mano sigue exigiendo autorización explícita
del propietario; el despliegue automático se dispara al fusionar en `main` o con
`workflow_dispatch` sobre `main`, con los checks del ruleset ya en verde.

## Nombres

Todos los nombres de recurso salen de la función `nombre(tipo, carga, entorno,
región)` de `main.bicep`: abreviatura del Cloud Adoption Framework, carga,
entorno, código de región y un sufijo estable de seis caracteres. Un `name:`
literal en un recurso de nivel superior es un hallazgo.

```bash
python3 scripts/comprobar-nombres-iac.py --autoprueba
```

La autoprueba comprueba que un nombre literal se rechaza, que uno calculado
pasa, que un parámetro con valor por defecto no sirve de puerta trasera, que el
mapa de abreviaturas y la lista de tipos coinciden y que la carga máxima cabe en
el límite de cada tipo. El módulo del presupuesto recibe el nombre ya resuelto;
la prueba también vigila ese argumento.

La identidad de migración se llama `id-comicteca-mig-…`: pone `mig` en la
posición del entorno para no chocar con la identidad de la aplicación. Es la
única excepción al patrón y el comprobador no la ve, porque solo valida el
primer argumento de `nombre(...)`.

## Validación

```bash
# Compilar. El JSON generado no se versiona.
bicep build infra/main.bicep --outfile infra/main.json

# Nombres y autoprueba.
python3 scripts/comprobar-nombres-iac.py --autoprueba

# Escaneo de configuración. Trivy no lee Bicep: se escanea el ARM compilado.
docker run --rm -e TRIVY_MISCONFIG_SCANNERS=azure-arm \
  -v "$PWD/infra:/src" aquasec/trivy:0.76.0 config \
  --severity CRITICAL,HIGH --exit-code 1 /src/main.json
```

El CI ejecuta estos tres pasos dentro del trabajo «Análisis estático (CodeQL)»
y publica el SARIF de Trivy; no añade un check nuevo al ruleset. Trivy no
evalúa las expresiones de ARM: los nombres calculados se ven como valores
vacíos. Por eso el escaneo de SQL deja un hallazgo MEDIUM (`AZU-0027`): la
auditoría está declarada, pero Trivy no resuelve la relación entre el servidor
—con nombre calculado— y su recurso hijo `auditingSettings`. El umbral del CI
es CRITICAL y HIGH, así que ese hallazgo no corta el trabajo. El escaneo del ARM
desplegado el 28 de noviembre de 2026, ya con la red pública limitada a servicios
de Azure, no dejó ningún hallazgo CRITICAL ni HIGH.

## Parámetros

`main.parameters.example.json` lleva las tres ubicaciones reales y marcadores en
los datos del tenant. El archivo
real, `infra/main.parameters.json`, está ignorado por Git. Los datos del tenant,
la cuenta permitida, el administrador de SQL, el correo de aviso y las tres
ubicaciones se pasan en el despliegue y no se versionan. La imagen debe ser pública: el registro es GHCR y
no se guardan credenciales de registro. `apiAudience` es el client ID (GUID) de
`Comicteca API`, no su Application ID URI: con tokens v2, `aud` es el GUID y
`api://…` da 401 (ver `../docs/entra-id.md`, apartados 4 y 6). `emailAlertas` es
opcional: si no se pasa, las tres alertas se crean pero no tienen grupo de acción
y no notifican.
