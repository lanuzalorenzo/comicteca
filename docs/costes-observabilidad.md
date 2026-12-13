# El coste de la observabilidad: qué se factura y qué no

> **Estado:** Diseño (2026-12-12). Propuesta pendiente de aprobación del propietario; se validará cuando exista una medida de ingesta del workspace y el lote de telemetría esté desplegado.

Piensa en la observabilidad como el recibo de la luz de la aplicación: no se paga por tener el contador, sino por lo que consume y por el tiempo que se guarda el histórico. En Azure, cada gigabyte de registro que entra, cada día extra de retención y cada regla de alerta tienen precio. Esta nota calcula cuánto puede costar la observabilidad de Comicteca, qué parte cae en la franja gratuita y qué controles acotan la factura. No despliega ni contrata nada: los precios son de la lista pública, los volúmenes son supuestos y la configuración propuesta queda pendiente de aprobación del propietario.

## Resumen

**Esta nota asume el lote de telemetría de `feat/telemetria-appinsights`, pendiente de merge.** En `main` no existen todavía Application Insights ni las alertas y la API no monta el exportador; el orden previsto es mergear primero la telemetría y después usar esta nota como análisis de su coste. En esa rama, la plantilla declara un workspace de Log Analytics `PerGB2018` con retención de 30 días, un recurso de Application Insights basado en workspace y tres alertas programadas sobre la tabla `requests` de Application Insights (en el workspace, `AppRequests`): 5xx por encima del 5 %, p95 por encima de 2 s y más de 5 fallos, evaluadas cada 5 minutos sobre los últimos 15. La API monta el exportador de Azure Monitor solo cuando existe `APPLICATIONINSIGHTS_CONNECTION_STRING`; sin ella arranca igual y no exporta. En la misma rama, [`docs/capacidades.md`](capacidades.md) mantiene la observabilidad en **Parcial** porque el exportador no está probado en el despliegue.

Con los precios de `eastus2` consultados el 12 de diciembre de 2026, el escenario central de **5 GB/mes, 30 días de retención y tres alertas a 5 minutos** cuesta **USD 4,50 al mes**: los 5 GB entran en la franja gratuita por cuenta de facturación, la retención de 30 días no supera los 31 días incluidos y las tres reglas suman USD 4,50. El mismo escenario a 20 GB/mes cuesta **USD 45,90** porque 15 GB se facturan a USD 2,76/GB. A 90 días, el peor caso añade USD 0,23, 1,14 o 4,57 según el volumen, siempre que la ingesta no sea de Application Insights; los datos de Application Insights tienen 90 días incluidos.

> **Propuesta pendiente de aprobación del propietario.** Muestreo limitado a 5 trazas/s, tope diario de 0,25 GB, retención de 30 días, sin archivo y presupuesto de 10 €/mes con avisos al 50 %, 80 % y 100 %. Coste esperado en el escenario de 5 GB/mes: USD 4,50/mes, sin convertir a euros en esta nota. No se aplica ningún cambio en este lote.

## Lo que hay y lo que se factura

### Piezas que entran en el coste

El inventario completo estará en [`infra/README.md`](../infra/README.md) cuando se fusione la rama de telemetría; este checkout aún no lo incluye. Para el coste solo importan cuatro piezas:

- **Workspace de Log Analytics** `PerGB2018`, retención interactiva de 30 días, en `eastus2` (`ubicacionContenedores`). Recibe tanto la telemetría de Application Insights como los logs de Container Apps, así que ambas comparten ingesta y retención.
- **Application Insights basado en workspace**: no añade un almacén aparte; su telemetría cae en las tablas `App*` del mismo workspace y se factura como ingesta de Analytics Logs.
- **Tres reglas programadas** cada 5 minutos: se facturan por regla y frecuencia, no por volumen consultado.
- **Presupuesto de suscripción** en [`infra/presupuesto.bicep`](../infra/presupuesto.bicep): no cuesta, pero es el control que avisa del gasto.

### Qué se factura y qué no

| Pieza | ¿Se factura? | Detalle |
|---|---|---|
| Ingesta de Analytics Logs | Sí, por GB | Se mide en GB de 10^9 bytes, sobre el tamaño facturable de las columnas, no sobre el JSON de entrada. La documentación estima que el tamaño facturable es, de media, un 25 % menor que el evento de entrada. |
| Retención interactiva | Solo por encima de lo incluido | 31 días incluidos en Analytics Logs; 90 días incluidos en datos de Application Insights. Se cobra por GB retenido y mes, prorrateado por día. |
| Retención de archivo o largo plazo | Sí, si se configura | Hasta 12 años; se consulta con trabajos de búsqueda, que se facturan aparte. No está configurada. |
| Consultas sobre Analytics Logs | No | El coste de la consulta interactiva está incluido. Esto incluye las consultas de las alertas, que no se cobran por GB explorado. |
| Consultas sobre Basic o Auxiliary Logs | Sí, por GB explorado | USD 0,005/GB. Los trabajos de búsqueda añaden el coste de ingerir el resultado. |
| Reglas de alerta | Sí, por regla y frecuencia | Una regla de log a 5 minutos cuesta USD 1,50/mes; la primera serie temporal está incluida. Las dimensiones adicionales se cobran aparte. |
| Notificaciones por correo | Franja gratuita | 1.000 correos al mes incluidos; después, USD 0,00002 por correo. SMS y voz se cobran aparte. |
| Presupuesto de Cost Management | No | El presupuesto y sus avisos por correo no tienen coste. |
| Métricas estándar y registro de actividad | No | Las métricas de plataforma estándar y el registro de actividad son gratuitos; no son objeto de esta nota. |

La franja gratuita **no es por workspace**: la lista de precios dice que los primeros **5 GB/mes por cuenta de facturación** de Analytics Logs son gratuitos. Con un solo workspace coincide con el workspace, pero un segundo workspace no duplica la franja. La antigua tarifa *Free Trial* (500 MB/día y 7 días) dejó de admitir workspaces nuevos en julio de 2022 y no se usa aquí. Tampoco se facturan tablas como `Usage`, `Heartbeat`, `AzureActivity` u `Operation`; la columna `_IsBillable` de cada registro lo indica.

## Precios verificados

Precios de lista de pago por uso, en USD, consultados el **12 de diciembre de 2026** en la [página oficial de precios de Azure Monitor](https://azure.microsoft.com/en-us/pricing/details/monitor/) y en la [Azure Retail Prices API](https://prices.azure.com/api/retail/prices), sin autenticación. La región es **`eastus2`**, la que declara la plantilla para el workspace y el entorno de Container Apps. No incluyen impuestos, descuentos ni conversión a euros.

| Concepto | Precio | Fuente y fecha |
|---|---|---|
| Ingesta de Analytics Logs, `eastus2` | USD 2,76/GB a partir de 5 GB/mes por cuenta de facturación; los primeros 5 GB a USD 0 | Retail API, filtro `serviceName eq 'Log Analytics' and armRegionName eq 'eastus2'`, consultada el 12/12/2026; `effectiveStartDate` 2018-02-01 |
| Retención interactiva de Analytics Logs, `eastus2` | USD 0,12/GB/mes por encima de los días incluidos | Retail API, mismo filtro, consultada el 12/12/2026; `effectiveStartDate` 2018-02-01 |
| Retención de largo plazo o archivo | USD 0,02/GB/mes | Retail API, `serviceName eq 'Azure Monitor'` y `meterName eq 'Data Archive'`, consultada el 12/12/2026 |
| Basic Logs | USD 0,50/GB | Retail API, `skuName eq 'Basic Logs'`, consultada el 12/12/2026 |
| Auxiliary Logs | USD 0,05/GB | Retail API, `skuName eq 'Auxiliary Logs'`, consultada el 12/12/2026 |
| Consulta de Basic o Auxiliary | USD 0,005/GB explorado | Retail API, `meterName eq 'Search Queries Scanned'`, consultada el 12/12/2026 |
| Trabajo de búsqueda | USD 0,005/GB explorado, más la ingesta del resultado | Retail API, `meterName eq 'Search Jobs Scanned'`, consultada el 12/12/2026 |
| Regla de log a 5 minutos | USD 1,50/regla/mes | Retail API, `skuName eq 'Alerts'` y `meterName eq 'Alerts System Log Monitored at 5 Minute Frequency'`, consultada el 12/12/2026; tabla de alertas de la página de precios |
| Regla de log a 15 minutos | USD 0,50/regla/mes | Retail API, misma familia, consultada el 12/12/2026 |
| Regla de log a 1 minuto | USD 3,00/regla/mes | Retail API, misma familia, consultada el 12/12/2026 |
| Correo | 1.000/mes incluidos; después USD 0,00002/correo | Retail API, `skuName eq 'Emails'`, consultada el 12/12/2026; tabla de notificaciones de la página de precios |

Para reproducir la consulta principal:

```bash
curl -s "https://prices.azure.com/api/retail/prices?\$filter=serviceName%20eq%20'Log%20Analytics'%20and%20armRegionName%20eq%20'eastus2'" \
  | python3 -c "import sys,json; [print(i['skuName'], i['meterName'], i['retailPrice'], i['unitOfMeasure'], i['tierMinimumUnits']) for i in json.load(sys.stdin)['Items']]"
```

La documentación de [costes de Azure Monitor Logs](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/cost-logs) (actualizada el 21 de septiembre de 2026) concreta las reglas de facturación: 31 días incluidos en Analytics Logs, 90 días en Application Insights, consulta de Analytics incluida y retención prorrateada por día. La de [retención](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/data-retention-configure) (actualizada el 11 de diciembre de 2026) añade que bajar la retención por debajo de 31 días no reduce el coste, porque esos 31 días ya están incluidos.

### Sensibilidad regional

`westeurope` es algo más cara que `eastus2`: **USD 2,99/GB** de ingesta y **USD 0,13/GB/mes** de retención, consultadas el 12/12/2026. Para 20 GB/mes y 30 días, el total pasaría de USD 45,90 a USD 49,35; a 90 días, de USD 50,47 a USD 54,30. La plantilla usa `eastus2`, así que los cálculos principales van con esa región.

## Escenarios con números

### Fórmulas

Con `G` = GB ingeridos al mes:

```text
ingesta facturable = max(0, G - 5) × 2,76 USD/GB
retención a 90 días (Analytics Logs que no son de Application Insights)
                    = G × (90 - 31) / 31 × 0,12 USD/GB/mes
alertas              = 3 reglas × 1,50 USD/regla/mes = 4,50 USD/mes
total                = ingesta facturable + retención + alertas
```

La retención a 90 días se calcula como 59 días adicionales sobre 31, porque el precio es mensual y la retención se prorratea por día. Se usa 31 como denominador del mes para que coincida con los 31 días incluidos; con un mes de 30 días el resultado cambia menos de un 4 %. Si toda la ingesta estuviera en tablas de Application Insights, los 90 días estarían incluidos y la retención sería cero. En un workspace mixto, la parte de Application Insights no paga retención hasta los 90 días y la parte de Container Apps sí paga los 59 días adicionales. Los 30 días configurados quedan por debajo de los 31 incluidos: no hay coste de retención.

**Los volúmenes son supuestos, no medidas.** Todavía no hay una serie histórica de ingesta del exportador; sirven para ver la forma del coste y el orden de magnitud.

### Tabla

| Ingesta/mes | GB facturables | 30 días | 90 días, todo Analytics no-AI | 90 días, todo Application Insights |
|---:|---:|---:|---:|---:|
| 1 GB | 0 | USD 4,50 | USD 4,73 | USD 4,50 |
| 5 GB | 0 | USD 4,50 | USD 5,64 | USD 4,50 |
| 20 GB | 15 GB | USD 45,90 | USD 50,47 | USD 45,90 |

Desglose para que se pueda reproducir:

- **1 GB/mes, 30 días:** ingesta `0 × 2,76 = 0`; retención `0`; alertas `4,50`; total **4,50**. A 90 días no-AI: retención `1 × 59/31 × 0,12 = 0,2284`; total **4,73**.
- **5 GB/mes, 30 días:** ingesta `0 × 2,76 = 0`; retención `0`; alertas `4,50`; total **4,50**. A 90 días no-AI: retención `5 × 59/31 × 0,12 = 1,1419`; total **5,64**.
- **20 GB/mes, 30 días:** ingesta `(20 - 5) × 2,76 = 41,40`; retención `0`; alertas `4,50`; total **45,90**. A 90 días no-AI: retención `20 × 59/31 × 0,12 = 4,5677`; total **50,47**.

### El coste de las tres alertas

Las tres reglas son de log, no de métrica, y se facturan por la frecuencia de evaluación, no por el número de evaluaciones ni por el volumen que consultan. A 5 minutos son **3 × USD 1,50 = USD 4,50/mes**. En un mes de 30 días cada regla se evalúa 8.640 veces (30 × 24 × 12), 25.920 evaluaciones en total; el precio es plano por regla. Si se bajaran a 15 minutos, las tres costarían **USD 1,50/mes** y se ahorrarían USD 3,00, a cambio de detectar hasta 10 minutos más tarde. A 1 minuto costarían **USD 9,00/mes**.

Las consultas de las alertas se ejecutan sobre `requests` (`AppRequests` en el workspace), una tabla de Analytics Logs: no añaden coste de consulta. Solo si se consultaran tablas Basic o Auxiliary se pagaría el GB explorado. Si una regla se ampliara con dimensiones, cada serie temporal adicional se facturaría aparte; las tres actuales no usan dimensiones.

Las notificaciones van a un grupo de acción de correo. Los 1.000 primeros correos del mes son gratuitos; un caso normal de una alerta al día por regla serían 90 correos al mes, dentro de la franja, e incluso con repeticiones la franja es amplia. No se propone SMS ni voz.

## Controles y su efecto

### Sobre el muestreo

Application Insights distingue dos estrategias en el exportador actual de OpenTelemetry:

- **Porcentaje fijo:** se envía una fracción constante de trazas (por ejemplo, el 10 %). El ahorro es proporcional y el coste es predecible, pero se pierden todas las trazas no muestreadas, no solo las repetitivas.
- **Limitado por tasa:** se envía como máximo un número de trazas por segundo; el resto se descarta. El distro de .NET para Azure Monitor usa **5 trazas/s por defecto**. Es el equivalente práctico al antiguo muestreo adaptativo del SDK 2.x, que ajustaba la tasa para no superar un objetivo. El adaptativo clásico no está en el exportador actual; no se propone.

El muestreo afecta a las trazas, no a las métricas. En .NET, los logs pueden seguir la decisión de la traza y descartarse con ella; si se muestrea demasiado, se pierden también logs de error asociados a trazas no muestreadas. Para una aplicación de poco tráfico, el límite de 5 trazas/s no debería recortar nada hoy, pero pone un techo al crecimiento. La comprobación es la consulta de porcentaje retenido que publica la [documentación de muestreo](https://learn.microsoft.com/en-us/azure/azure-monitor/app/sampling): `100/avg(ItemCount)` por tipo y hora, con los nombres de tabla del workspace (`App*`).

### Tabla de controles

| Control | Qué ahorra | Qué se pierde | Cómo se comprueba |
|---|---|---|---|
| Muestreo fijo, por ejemplo 25 % | Aproximadamente el 75 % de las trazas y de los logs que las siguen | Las trazas no muestreadas; una incidencia rara puede no aparecer | `union AppRequests, AppDependencies, AppPageViews, AppBrowserTimings, AppExceptions, AppTraces \| summarize RetainedPercentage = 100/avg(ItemCount) by bin(TimeGenerated, 1h), Type` |
| Muestreo limitado a 5 trazas/s | Solo lo que supere el límite; con poco tráfico, nada, pero acota una subida | Las trazas por encima del límite; los logs que las sigan | La misma consulta de `ItemCount`; comparar antes y después de un pico |
| Tope diario del workspace de 0,25 GB/día | Como máximo unos 7,5 GB/mes; la ingesta facturable máxima sería 2,5 GB × 2,76 = USD 6,90, más USD 4,50 de alertas | Al llegar al tope se deja de recoger durante el resto del día; las alertas pueden quedarse ciegas | Evento en `Operation` de categoría `LogManagement`, aviso en el portal y `Usage` por día; el tope no es exacto y lo que entra por encima también se factura |
| Retención de 30 días en vez de 90 | Evita los 59 días adicionales de las tablas que no son de Application Insights | Menos historia para investigar; los datos de Application Insights también se recortan a 30 días | Retención del workspace y de cada tabla; `Usage` por `DataType` |
| Tablas Basic para logs de consola | USD 0,50/GB en vez de USD 2,76/GB; un 82 % menos en esa tabla | KQL completo y alertas completas; Basic usa alertas simples y cobra la consulta a USD 0,005/GB | Plan de la tabla en el portal o en la API; la tabla `ContainerAppConsoleLogs` admite Basic y Auxiliary; `AppRequests` no |
| Tablas Auxiliary para logs muy verbosos | USD 0,05/GB, el más barato | Sin alertas; consulta facturada y pensada para búsquedas, no para diagnóstico en tiempo real | Plan de la tabla y consulta con `search`; no vale para `AppRequests` |
| Filtrar en origen: `Warning` en producción y fuera `/health` | Proporcional a lo que se descarte; los health checks de Container Apps pueden ser una parte grande del ruido | Menos detalle de peticiones sanas y de los health checks | `Usage` por `DataType`; `AppRequests \| summarize count() by Name`; `AppTraces \| summarize count() by SeverityLevel` |
| Bajar las alertas a 15 minutos | USD 3,00/mes (de 4,50 a 1,50) | Hasta 10 minutos más de latencia en el aviso | `evaluationFrequency` de cada regla y la factura de alertas |
| Presupuesto de Cost Management | No ahorra por sí solo: avisa antes de que el gasto se salga | No detiene el gasto; los datos tardan de 8 a 24 horas y se evalúa cada 24 horas | Cost Management > Presupuestos; correo de aviso; análisis de coste por grupo de recursos y servicio |

El tope diario es un seguro, no una herramienta de optimización: la propia documentación advierte de que, al alcanzarlo, se deja de recoger y se pierde visibilidad. Para el día a día, el filtrado en origen y el muestreo son mejores; el tope solo evita una factura descontrolada por un bucle o un pico.

## Decisión propuesta

Propuesta para Comicteca, **pendiente de aprobación del propietario**. No se aplica en este lote: ni plantilla, ni portal, ni presupuesto.

| Palanca | Propuesta | Efecto |
|---|---|---|
| Muestreo | Dejar explícito el límite de **5 trazas/s** en el exportador; no bajar a porcentaje fijo mientras el volumen medido sea inferior a 5 GB/mes | Con el tráfico actual no recorta; acota una subida. Si durante dos meses seguidos se superan 5 GB/mes, bajar a 2 trazas/s o a un 25 % fijo, con la medida delante |
| Tope diario | **0,25 GB/día** en el workspace y en Application Insights; el efectivo es el mínimo de los dos | Techo de unos 7,5 GB/mes; coste máximo aproximado de USD 11,40/mes contando alertas, antes de retención |
| Retención | **30 días** interactivos para todo el workspace; sin retención de archivo | No hay coste de retención. Si se necesitan 90 días, las tablas de Application Insights los tienen incluidos, pero las de Container Apps pagarían 59 días extra |
| Alertas | Mantener las **tres a 5 minutos** | USD 4,50/mes; no se cambia la detección por ahorrar USD 3,00 |
| Filtrado en origen | `Warning` para `Microsoft.AspNetCore` y ruido de infraestructura; `Information` solo para `Comicteca`; excluir `/health` de la telemetría de peticiones | Reduce logs de peticiones sanas y health checks; conserva errores y escrituras |
| Presupuesto | **10 €/mes** en la suscripción, con avisos al 50 % y 80 % del gasto real y al 100 % de la previsión | El presupuesto actual de 1 € es inferior a los USD 4,50 de las alertas; 10 € dejan margen para el escenario de 5 GB y avisan antes del de 20 GB. No es una conversión de USD a EUR: la factura aplica su tipo de cambio |

**Coste esperado del escenario elegido:** 5 GB/mes, 30 días, tres alertas a 5 minutos = **USD 4,50/mes**. Si el volumen real es 1 GB/mes, el total sigue siendo USD 4,50; si es 20 GB/mes, sube a USD 45,90. El presupuesto de 10 € no cubre el escenario de 20 GB: precisamente por eso avisa. Para cubrirlo habría que subirlo a un umbral del orden de 50 € o aceptar que el aviso llegue antes.

La propuesta no toca la plantilla. Cuando el propietario la apruebe, el orden es: fijar el muestreo y el filtrado en el exportador, medir una semana, ajustar el tope al volumen observado y solo entonces mover el presupuesto. El tope y el presupuesto no se ponen a ciegas.

## Cómo se comprueba

Comandos y consultas que no se han ejecutado en este lote porque requieren credenciales o un despliegue. Las consultas van contra el workspace de Log Analytics, así que usan los nombres de tabla `App*` y las columnas `TimeGenerated`, `ItemCount` y `Type`; en el esquema clásico de Application Insights los mismos datos se llaman `requests`, `timestamp`, `itemCount` e `itemType`.

- **Volumen facturable por tabla**, sobre la tabla `Usage`, que no se factura:

```kusto
Usage
| where TimeGenerated > ago(31d)
| where IsBillable == true
| summarize GB = sum(Quantity) / 1000 by DataType
| sort by GB desc
```

- **Muestreo retenido**, sobre las tablas de Application Insights:

```kusto
union AppRequests, AppDependencies, AppPageViews, AppBrowserTimings, AppExceptions, AppTraces
| where TimeGenerated > ago(1d)
| summarize RetainedPercentage = 100 / avg(ItemCount) by bin(TimeGenerated, 1h), Type
```

- **Ruido de health checks**:

```kusto
AppRequests
| where TimeGenerated > ago(7d)
| summarize Peticiones = count() by Name
| sort by Peticiones desc
```

- **Tope diario:** buscar el evento de `Operation` con categoría `LogManagement` y revisar el aviso del portal; comparar `Usage` del día con el tope.
- **Presupuesto:** Cost Management > Presupuestos, con el gasto real y la previsión; los avisos por correo llegan con la latencia de 8 a 24 horas que documenta Microsoft.
- **Precio:** repetir la consulta a la Retail Prices API y comparar `retailPrice` y `tierMinimumUnits`; si cambia la región, repetir con `armRegionName`.

## Lo que no puedo afirmar

- **No hay medida de ingesta.** Los 1, 5 y 20 GB/mes son supuestos de trabajo, no una serie del workspace. El coste real se sabrá con `Usage` y con la factura.
- **No hay medidas de muestreo.** El límite de 5 trazas/s es el valor documentado por defecto del distro; no se ha comprobado con una consulta en este despliegue.
- **No hay conversión a euros.** Los precios son USD de la lista pública y el presupuesto está en euros; la factura aplica el tipo de cambio y los impuestos que correspondan.
- **No hay compromiso de compra.** Los *commitment tiers* empiezan en 100 GB/día, muy por encima de estos escenarios, y tienen 31 días de compromiso; no se contratan.
- **No hay retención de archivo.** El precio de USD 0,02/GB/mes es de referencia; no se configura ni se consulta con trabajos de búsqueda.
- **No se ha probado el exportador en Azure.** En la rama de telemetría, la observabilidad sigue en **Parcial** en `docs/capacidades.md`; esta nota es de diseño y no sustituye la validación del exportador desplegado.

## Fuera de alcance

- Desplegar o modificar `infra/main.bicep`, `infra/README.md`, `docs/capacidades.md` o `scripts/comprobar-nombres-iac.py`.
- Contratar compromisos de ingesta, cambiar la región o añadir un segundo workspace.
- Configurar retención de archivo, trabajos de búsqueda, restauración de datos, exportación a Storage o Event Hubs.
- Añadir SMS, voz, webhooks, Logic Apps o cualquier notificación de pago.
- Ejecutar consultas contra Azure, abrir el portal o usar credenciales. Todo lo que requiere acceso o gasto queda para el propietario.

## Fuentes

Consultadas el **12 de diciembre de 2026**:

- [Precios de Azure Monitor](https://azure.microsoft.com/en-us/pricing/details/monitor/): tabla de ingestión, retención, alertas y notificaciones; nota de los 5 GB/mes por cuenta de facturación.
- [Azure Retail Prices API](https://prices.azure.com/api/retail/prices): precios de `eastus2` y `westeurope` sin autenticación; filtros citados en la tabla.
- [Costes de Azure Monitor Logs](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/cost-logs): tamaño facturable, tablas excluidas, 31/90 días incluidos, compromisos y consultas.
- [Retención de datos en un workspace](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/data-retention-configure): retención interactiva y de largo plazo, y efecto de bajar de 31 días.
- [Tope diario del workspace](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/daily-cap): funcionamiento, mínimo entre Application Insights y workspace, y aviso de pérdida de visibilidad.
- [Planes de tabla](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/logs-table-plans): Analytics, Basic y Auxiliary; cambios y limitaciones.
- [Muestreo en Application Insights](https://learn.microsoft.com/en-us/azure/azure-monitor/app/sampling): porcentaje fijo, limitado por tasa y consulta de porcentaje retenido.
- [Configuración de OpenTelemetry](https://learn.microsoft.com/en-us/azure/azure-monitor/app/opentelemetry-configuration): variables de muestreo y valor por defecto de 5 trazas/s.
- [Grupos de acción](https://learn.microsoft.com/en-us/azure/azure-monitor/alerts/action-groups): tipos de notificación y verificación del correo.
- [Presupuestos de Cost Management](https://learn.microsoft.com/en-us/azure/cost-management-billing/costs/tutorial-acm-create-budgets): umbrales, latencia de datos y avisos.
- [Análisis de uso](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/analyze-usage): consultas de `Usage` y `_BilledSize`.
- [Tabla `Usage`](https://learn.microsoft.com/en-us/azure/azure-monitor/reference/tables/usage): `Quantity` en MB, `IsBillable` y `DataType`.
- [Tabla `ContainerAppConsoleLogs`](https://learn.microsoft.com/en-us/azure/azure-monitor/reference/tables/containerappconsolelogs): soporte de Basic y Auxiliary.
- [Tabla `AppRequests`](https://learn.microsoft.com/en-us/azure/azure-monitor/reference/tables/apprequests): sin soporte de Basic ni Auxiliary.
