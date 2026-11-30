# Infraestructura

> **Estado:** Validado (2026-11-30). La pila de la fase 2 está desplegada en
> `rg-comicteca-dev`: Static Web App, Log Analytics, entorno de Container Apps,
> API, identidades, servidor SQL con la base gratuita y presupuesto de 1 €. La
> web está publicada y medida; la sesión real quedó probada el 29 de noviembre
> de 2026, la copia automática de la base se restauró y se comprobó ese mismo
> día, y el gasto medido del mes fue de 0 € de aplicación más 0,06 € puntuales
> atribuidos a la verificación de la copia. Crear recursos exige autorización explícita
> del propietario.
>
> **Evidencia:** el despliegue, la restauración de la copia automática y el gasto
> medido están en [`docs/plan.md`](../docs/plan.md).

Plantillas Bicep de la fase 2.

## Qué crea

| Pieza | Recurso | Oferta |
|---|---|---|
| `logAnalytics` | `Microsoft.OperationalInsights/workspaces` | 30 días de retención |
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

## Publicación de la web

El recurso `web` y su origen en `Cors__AllowedOrigins__0` ya están en
`main.bicep`. El workflow `SWA` publica en cada push a `main`, previa aprobación
del entorno `swa`, con `scripts/preparar-swa.py` y el secreto
`AZURE_STATIC_WEB_APPS_API_TOKEN`. El origen de la API sale de `inputs.api_url`
en el disparo manual o de la variable `SWA_API_URL` en el push. El entorno exige
la aprobación del propietario —la única cuenta, que puede aprobar su propio
despliegue—, no admite que el administrador la omita y solo acepta despliegues
desde la rama `main`; la política está puesta y se ejercitó el 30 de noviembre
de 2026, con el propietario aprobando el despliegue de este mismo cambio
([run 46409776663](https://github.com/lanuzalorenzo/comicteca/actions/runs/46409776663)). Lleva
las variables `AUTENTICACION_AUTHORITY`,
`AUTENTICACION_CLIENT_ID` y `AUTENTICACION_API_SCOPE`; las dos URI de retorno del
host están en el registro `Comicteca Web`.

**Desplegada el 2026-11-28.** `stapp-comicteca-dev-eus2-ynl2xg` sirve
`https://proud-river-088fa220f.3.azurestaticapps.net` y
`scripts/comprobar-swa.sh` mide 19 comprobaciones, 0 fallos, sobre la dirección
publicada. La API responde en `https://ca-comicteca-dev-eus2-ynl2xg.delightfulriver-5251b26a.eastus2.azurecontainerapps.io`
y la base tiene la colección del propietario migrada (recuento no publicado). Bitácoras
`2026-11-28-swa-recurso-y-entorno.md` y `2026-11-30-proteccion-swa.md`.

Regiones, por las restricciones de la suscripción: la web y el cómputo en
`eastus2`; el servidor SQL y la base en `centralus`; las identidades en
`spaincentral`. `main.bicep` ya no usa una sola `location`: tiene `ubicacionWeb`,
`ubicacionContenedores` y `ubicacionSql`.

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
`api://…` da 401 (ver `../docs/entra-id.md`, apartados 4 y 6).
