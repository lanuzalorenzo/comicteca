targetScope = 'resourceGroup'

// Infraestructura de referencia para Azure. Está preparada y sin desplegar
// desde el 28 de diciembre de 2026: los recursos de Azure se borraron ese día.
// La plantilla se compila y se escanea en el CI; desplegarla exige autorización
// explícita y un disparo manual de los workflows.
//
// Los nombres de recurso salen siempre de `nombre(tipo, carga, entorno, región)`,
// que aplica las abreviaturas del Cloud Adoption Framework y añade un sufijo
// estable. Un `name:` literal en un recurso de nivel superior es un hallazgo:
// lo comprueba `scripts/comprobar-nombres-iac.py` en el CI.

@description('Carga o aplicación. Se usa en el nombre de todos los recursos.')
@minLength(3)
// Diez caracteres dejan el nombre de `cae` en 31 con la región más larga
// (`eus2`): 3 + 1 + 10 + 1 + 4 + 1 + 4 + 1 + 6. El límite del entorno de
// Container Apps es 32 y no se puede pasar.
@maxLength(10)
param carga string = 'comicteca'

@description('Entorno del despliegue.')
@allowed([
  'dev'
  'prod'
])
param entorno string = 'dev'

@description('Región de Azure. Por defecto, la del grupo de recursos.')
param location string = resourceGroup().location

@description('Región de la Static Web App: el tipo no existe en todas las regiones.')
param ubicacionWeb string = 'eastus2'

@description('Región del entorno de Container Apps: la suscripción solo admite un entorno de Container Apps.')
param ubicacionContenedores string = 'eastus2'

@description('Región de Azure SQL: la oferta gratuita no está en todas.')
param ubicacionSql string = 'centralus'

@description('Imagen de la API, con etiqueta o digest. El registro es público: no lleva credenciales.')
param imagen string

@description('Identificador del tenant de Microsoft Entra ID.')
param tenantId string

@description('Client ID (GUID) de la API que espera la audiencia. Con tokens v2 no es su Application ID URI: api:// da 401.')
param apiAudience string

@description('oid de la cuenta que puede usar la aplicación.')
param cuentaPermitida string

@description('Client IDs (azp) autorizados a pedir tokens para la API. Si está vacío, la puerta es solo la cuenta permitida.')
param clientesPermitidos array = []

@description('Nombre del administrador de Microsoft Entra ID para Azure SQL.')
param administradorSql string

@description('objectId del administrador de Microsoft Entra ID para Azure SQL.')
param administradorSqlObjectId string

@description('Correo que recibe los avisos del presupuesto. Se pasa en el despliegue, no se versiona.')
param emailAviso string

@description('Correo que recibe las alertas de la API. Opcional: sin él las alertas se ven en el portal pero no notifican.')
param emailAlertas string = ''

@description('Importe mensual del presupuesto, en euros.')
@minValue(1)
param importePresupuesto int = 1

@description('Primer día del periodo del presupuesto, en ISO 8601.')
param inicioPresupuesto string = '2026-12-01T00:00:00Z'

@description('Último día del periodo del presupuesto, en ISO 8601.')
param finPresupuesto string = '2027-11-30T00:00:00Z'

// Abreviaturas de los nombres de recurso. Las de los tipos estándar siguen el
// CAF; `alert5xx`, `alertlat` y `alertfal` son etiquetas locales para que cada
// alerta tenga un nombre propio. La función falla si se le pasa un tipo que no
// está en la lista: un tipo inventado no se convierte en un nombre plausible.
func abreviaturaTipo(tipo string) string => {
  log: 'log'
  appi: 'appi'
  ag: 'ag'
  ca: 'ca'
  cae: 'cae'
  sql: 'sql'
  sqldb: 'sqldb'
  stapp: 'stapp'
  id: 'id'
  bt: 'bt'
  alert5xx: 'alert5xx'
  alertlat: 'alertlat'
  alertfal: 'alertfal'
}[tipo]

// Códigos de región del CAF. Una región desconocida cae a sus tres primeras
// letras, que siguen siendo válidas para todos los tipos que se crean aquí.
func regiones() object => {
  westeurope: 'weu'
  northeurope: 'neu'
  spaincentral: 'esc'
  eastus: 'eus'
  eastus2: 'eus2'
  westus: 'wus'
  westus2: 'wus2'
  centralus: 'cus'
  uksouth: 'uks'
  francecentral: 'frc'
  germanywestcentral: 'gwc'
  swedencentral: 'swc'
  italynorth: 'itn'
}

func abreviaturaRegion(region string) string =>
  union({ '${region}': substring(toLower(region), 0, 3) }, regiones())[region]

// Patrón del CAF: <tipo>-<carga>-<entorno>-<región>-<sufijo>. El sufijo es
// estable por suscripción y grupo de recursos, y hace únicos los nombres que
// Azure exige globales (SQL Server y Static Web Apps).
func nombre(tipo string, carga string, entorno string, region string) string =>
  '${abreviaturaTipo(tipo)}-${toLower(carga)}-${toLower(entorno)}-${abreviaturaRegion(region)}-${substring(uniqueString(subscription().id, resourceGroup().id), 0, 6)}'

var nombreLogAnalytics = nombre('log', carga, entorno, ubicacionContenedores)
var nombreAppInsights = nombre('appi', carga, entorno, ubicacionContenedores)
var nombreGrupoAccion = nombre('ag', carga, entorno, ubicacionContenedores)
var nombreAlerta5xx = nombre('alert5xx', carga, entorno, ubicacionContenedores)
var nombreAlertaLatencia = nombre('alertlat', carga, entorno, ubicacionContenedores)
var nombreAlertaFallos = nombre('alertfal', carga, entorno, ubicacionContenedores)
var nombreEntornoContenedores = nombre('cae', carga, entorno, ubicacionContenedores)
var nombreApi = nombre('ca', carga, entorno, ubicacionContenedores)
var nombreServidorSql = nombre('sql', carga, entorno, ubicacionSql)
var nombreBaseSql = nombre('sqldb', carga, entorno, ubicacionSql)
var nombreWeb = nombre('stapp', carga, entorno, ubicacionWeb)
var nombreIdentidad = nombre('id', carga, entorno, location)
var nombrePresupuesto = nombre('bt', carga, entorno, location)

var autoridad = '${environment().authentication.loginEndpoint}${tenantId}/v2.0'
var origenWeb = 'https://${web.properties.defaultHostname}'
var cadenaAplicacion = 'Server=tcp:${nombreServidorSql}${environment().suffixes.sqlServerHostname},1433;Database=${nombreBaseSql};Authentication=Active Directory Default;Encrypt=True;TrustServerCertificate=False;Pooling=False'
var cadenaMigraciones = 'Server=tcp:${nombreServidorSql}${environment().suffixes.sqlServerHostname},1433;Database=${nombreBaseSql};Authentication=Active Directory Managed Identity;User Id=${identidadMigraciones.properties.clientId};Encrypt=True;TrustServerCertificate=False;Pooling=False'
var entornoClientesPermitidos = [for (cliente, indice) in clientesPermitidos: {
  name: 'Autenticacion__ClientesPermitidos__${indice}'
  value: cliente
}]

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: nombreLogAnalytics
  location: ubicacionContenedores
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
}

// Application Insights basado en workspace: la telemetría cae en el mismo Log
// Analytics que los logs del entorno y las consultas de las alertas se lanzan
// contra su tabla `requests`. La API recibe la connection string como variable
// de entorno; sin ella arranca igual y no exporta.
resource appInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: nombreAppInsights
  location: ubicacionContenedores
  kind: 'web'
  properties: {
    Application_Type: 'web'
    IngestionMode: 'LogAnalytics'
    WorkspaceResourceId: logAnalytics.id
  }
}

// El grupo de acción solo existe si hay correo. Sin correo, las alertas se ven
// en el portal pero no envían aviso: no se inventa una dirección.
var hayCorreoAlertas = !empty(emailAlertas)

resource grupoAccion 'Microsoft.Insights/actionGroups@2023-01-01' = if (hayCorreoAlertas) {
  name: nombreGrupoAccion
  location: 'Global'
  properties: {
    groupShortName: substring(nombreGrupoAccion, 0, 12)
    enabled: true
    emailReceivers: [
      {
        name: 'correo-alertas'
        emailAddress: emailAlertas
        useCommonAlertSchema: true
      }
    ]
  }
}

// Tres alertas sobre la tabla `requests` de Application Insights. La consulta
// devuelve un único valor por ventana; el umbral se evalúa cada 5 minutos sobre
// los últimos 15. Si el grupo de acción no existe, la alerta se ve en el portal
// y no notifica.
resource alerta5xx 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: nombreAlerta5xx
  location: ubicacionContenedores
  properties: {
    description: 'Más del 5 % de las peticiones responden con 5xx en 15 minutos.'
    severity: 2
    enabled: true
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    scopes: [
      appInsights.id
    ]
    criteria: {
      allOf: [
        {
          query: 'requests | where timestamp > ago(15m) | summarize total = count(), errores = countif(resultCode startswith "5") | where total > 0 | project tasa = todouble(errores) / todouble(total)'
          timeAggregation: 'Average'
          operator: 'GreaterThan'
          threshold: json('0.05')
          failingPeriods: {
            numberOfEvaluationPeriods: 2
            minFailingPeriodsToAlert: 2
          }
        }
      ]
    }
    actions: {
      actionGroups: hayCorreoAlertas ? [grupoAccion.id] : []
    }
  }
}

resource alertaLatencia 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: nombreAlertaLatencia
  location: ubicacionContenedores
  properties: {
    description: 'El percentil 95 de la latencia de las peticiones supera los 2 s en 15 minutos.'
    severity: 3
    enabled: true
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    scopes: [
      appInsights.id
    ]
    criteria: {
      allOf: [
        {
          query: 'requests | where timestamp > ago(15m) | summarize p95 = percentile(duration, 95) | where p95 > 0 | project p95'
          timeAggregation: 'Average'
          operator: 'GreaterThan'
          threshold: 2000
          failingPeriods: {
            numberOfEvaluationPeriods: 2
            minFailingPeriodsToAlert: 2
          }
        }
      ]
    }
    actions: {
      actionGroups: hayCorreoAlertas ? [grupoAccion.id] : []
    }
  }
}

resource alertaFallos 'Microsoft.Insights/scheduledQueryRules@2023-03-15-preview' = {
  name: nombreAlertaFallos
  location: ubicacionContenedores
  properties: {
    description: 'Más de 5 peticiones fallidas en 15 minutos.'
    severity: 2
    enabled: true
    evaluationFrequency: 'PT5M'
    windowSize: 'PT15M'
    scopes: [
      appInsights.id
    ]
    criteria: {
      allOf: [
        {
          query: 'requests | where timestamp > ago(15m) | where success == false'
          timeAggregation: 'Count'
          operator: 'GreaterThan'
          threshold: 5
          failingPeriods: {
            numberOfEvaluationPeriods: 2
            minFailingPeriodsToAlert: 2
          }
        }
      ]
    }
    actions: {
      actionGroups: hayCorreoAlertas ? [grupoAccion.id] : []
    }
  }
}

resource entornoContenedores 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: nombreEntornoContenedores
  location: ubicacionContenedores
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

resource identidad 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: nombreIdentidad
  location: location
}

// Identidad aparte para las migraciones: es la única que recibe DDL. La API
// lleva su cadena y la usa al arrancar, no en las peticiones.
// Riesgo residual aceptado: mientras las migraciones vivan en el mismo proceso
// que la API, el contenedor tiene las dos identidades y la cadena con DDL en su
// configuración. La separación protege del uso (las peticiones usan la cadena
// sin DDL), no de la lectura; se cierra cuando las migraciones salgan a un
// trabajo aparte. El nombre pone `mig` en la posición de entorno para no
// chocar con la identidad de la aplicación; la excepción está en infra/README.md.
resource identidadMigraciones 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: nombre('id', carga, 'mig', location)
  location: location
}

resource api 'Microsoft.App/containerApps@2024-03-01' = {
  name: nombreApi
  location: ubicacionContenedores
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identidad.id}': {}
      '${identidadMigraciones.id}': {}
    }
  }
  properties: {
    managedEnvironmentId: entornoContenedores.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'http'
        allowInsecure: false
      }
    }
    template: {
      containers: [
        {
          name: 'api'
          image: imagen
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
          env: concat([
            {
              name: 'Datos__Proveedor'
              value: 'SqlServer'
            }
            {
              name: 'Datos__RutaCsv'
              value: '/app/data/coleccion.csv'
            }
            {
              name: 'ConnectionStrings__Comicteca'
              value: cadenaAplicacion
            }
            {
              name: 'ConnectionStrings__ComictecaMigraciones'
              value: cadenaMigraciones
            }
            {
              // Mismo patrón que el resto de cadenas: valor plano, generado en
              // el despliegue. El exportador de la API solo se activa si llega.
              name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
              value: appInsights.properties.ConnectionString
            }
            {
              name: 'AZURE_CLIENT_ID'
              value: identidad.properties.clientId
            }
            {
              name: 'AZURE_TENANT_ID'
              value: tenantId
            }
            {
              name: 'Autenticacion__Modo'
              value: 'EntraId'
            }
            {
              name: 'Autenticacion__Authority'
              value: autoridad
            }
            {
              name: 'Autenticacion__Audience'
              value: apiAudience
            }
            {
              name: 'Autenticacion__CuentaPermitida'
              value: cuentaPermitida
            }
            {
              name: 'Cors__AllowedOrigins__0'
              value: origenWeb
            }
          ], entornoClientesPermitidos)
          probes: [
            {
              type: 'Startup'
              httpGet: {
                path: '/health'
                port: 8080
                scheme: 'HTTP'
              }
              initialDelaySeconds: 5
              periodSeconds: 5
              failureThreshold: 30
            }
            {
              type: 'Liveness'
              httpGet: {
                path: '/health'
                port: 8080
                scheme: 'HTTP'
              }
              periodSeconds: 30
            }
            {
              type: 'Readiness'
              httpGet: {
                path: '/health'
                port: 8080
                scheme: 'HTTP'
              }
              periodSeconds: 10
            }
          ]
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
}

resource servidorSql 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: nombreServidorSql
  location: ubicacionSql
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: 'User'
      login: administradorSql
      sid: administradorSqlObjectId
      tenantId: tenantId
      azureADOnlyAuthentication: true
    }
  }

  // El acceso público queda limitado a servicios de Azure. Con Entra ID
  // obligatorio y sin contraseñas, la regla no abre la base a anónimos.
  // Riesgo residual aceptado: `publicNetworkAccess: Enabled` y esta regla
  // permiten conexiones desde cualquier recurso de Azure, no solo desde la API.
  // Se acota con autenticación solo de Entra ID, TLS 1.2, auditoría y sin
  // contraseñas; un punto de conexión privado queda fuera del coste preparado.
  resource firewallAzure 'firewallRules' = {
    name: 'AllowAzureServices'
    properties: {
      startIpAddress: '0.0.0.0'
      endIpAddress: '0.0.0.0'
    }
  }

  // El nombre `default` lo impone Azure para la configuración de auditoría del
  // servidor; no es un nombre de recurso que se pueda elegir.
  resource auditoria 'auditingSettings' = {
    name: 'default'
    properties: {
      state: 'Enabled'
      isAzureMonitorTargetEnabled: true
      retentionDays: 90
      auditActionsAndGroups: [
        'SUCCESSFUL_DATABASE_AUTHENTICATION_GROUP'
        'FAILED_DATABASE_AUTHENTICATION_GROUP'
        'BATCH_COMPLETED_GROUP'
      ]
    }
  }
}

// Oferta gratuita: serverless, auto-pausa al agotar la cuota y sin agrupación
// de conexiones en la cadena de la API. La conectividad y los usuarios de la
// base se completan en un cambio posterior; aquí la base nace cerrada.
resource baseSql 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: servidorSql
  name: nombreBaseSql
  location: ubicacionSql
  sku: {
    name: 'GP_S_Gen5_2'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: 2
  }
  properties: {
    collation: 'SQL_Latin1_General_CP1_CI_AS'
    maxSizeBytes: 34359738368
    minCapacity: json('0.5')
    autoPauseDelay: 60
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
    readScale: 'Disabled'
    zoneRedundant: false
  }
}

resource web 'Microsoft.Web/staticSites@2022-03-01' = {
  name: nombreWeb
  location: ubicacionWeb
  sku: {
    name: 'Free'
    tier: 'Free'
  }
  properties: {}
}

// El presupuesto vive en la suscripción, no en el grupo de recursos: se crea
// con un módulo aparte. El nombre lo calcula la misma función y se pasa ya
// resuelto. Tres avisos: al 50 % y al 80 % del gasto real y al 100 % de la
// previsión.
module presupuesto 'presupuesto.bicep' = {
  name: 'presupuesto'
  scope: subscription()
  params: {
    nombrePresupuesto: nombrePresupuesto
    importe: importePresupuesto
    inicio: inicioPresupuesto
    fin: finPresupuesto
    emailAviso: emailAviso
  }
}

output apiUrl string = 'https://${api.properties.configuration.ingress.fqdn}'
output webUrl string = 'https://${web.properties.defaultHostname}'
output sqlServerFqdn string = servidorSql.properties.fullyQualifiedDomainName
output identityClientId string = identidad.properties.clientId
