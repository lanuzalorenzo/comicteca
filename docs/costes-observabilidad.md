# El coste de la observabilidad: qué se factura y qué no

> **Estado:** Diseño y cálculo de referencia (14 de diciembre de 2026; revisado
> el 28 de diciembre de 2026). **No hay nada desplegado**: los recursos de Azure
> se borraron el 28 de diciembre de 2026 y la plantilla está preparada para un
> despliegue futuro. No existe medida de ingesta ni factura de Comicteca.

Esta nota calcula cuánto puede costar la observabilidad de Comicteca en Azure,
qué parte cae en la franja gratuita y qué controles acotan la factura. No
despliega ni contrata nada: los precios son de la lista pública, los volúmenes
son supuestos y la configuración elegida está aprobada, pero no aplicada.

## Resumen

La plantilla `infra/main.bicep` declara:

- un workspace de Log Analytics `PerGB2018` con retención de 30 días en
  `eastus2`;
- Application Insights basado en workspace, con la misma retención;
- tres alertas programadas cada 5 minutos sobre los últimos 15 minutos:
  más del 5 % de 5xx, p95 por encima de 2 s y más de 5 peticiones fallidas;
- un grupo de acción opcional solo si se informa `emailAlertas`;
- un presupuesto mensual en `infra/presupuesto.bicep` (1 € por defecto, avisos
  al 50 % y 80 % del gasto real y al 100 % de la previsión).

La API (`TelemetriaDeAzure.cs`) registra el exportador de Azure Monitor **solo**
cuando existe `APPLICATIONINSIGHTS_CONNECTION_STRING` o
`ApplicationInsights:ConnectionString`. Sin ella arranca igual y no exporta. En
la pila local la telemetría es local (trazas y métricas de OpenTelemetry y
diagnóstico Android) y no llama a Azure.

Con precios de `eastus2` consultados el 12 de diciembre de 2026, el escenario de
**5 GB/mes, 30 días de retención y tres alertas a 5 minutos** cuesta
**USD 4,50/mes**: los 5 GB entran en la franja gratuita por cuenta de
facturación, la retención de 30 días no supera los 31 días incluidos y las tres
reglas suman USD 4,50. A 20 GB/mes el mismo escenario cuesta **USD 45,90**
porque 15 GB se facturan a USD 2,76/GB.

> **Decisión del propietario (2026-12-14).** Muestreo limitado a 5 trazas/s,
> tope diario de 0,25 GB, retención de 30 días, sin archivo y presupuesto de
> 10 €/mes con avisos al 50 % y 80 % del gasto real y al 100 % de la previsión.
> No se aplicó ningún cambio en la plantilla ni hay medida que lo compruebe.

## Qué se factura y qué no

| Pieza | ¿Se factura? | Detalle |
|---|---|---|
| Ingesta de Analytics Logs | Sí, por GB | Se mide sobre el tamaño facturable de las columnas, no sobre el JSON de entrada; suele ser algo menor. |
| Retención interactiva | Solo por encima de lo incluido | 31 días incluidos en Analytics Logs; 90 días incluidos en datos de Application Insights. |
| Retención de archivo o largo plazo | Sí, si se configura | No está configurada. |
| Consultas sobre Analytics Logs | No | Incluidas; las consultas de alertas no se cobran por GB explorado. |
| Consultas sobre Basic o Auxiliary Logs | Sí, por GB explorado | No se usan en esta configuración. |
| Reglas de alerta | Sí, por regla y frecuencia | Una regla de log a 5 minutos cuesta USD 1,50/mes; la primera serie temporal está incluida. |
| Notificaciones por correo | Franja gratuita | 1.000 correos al mes incluidos. |
| Presupuesto de Cost Management | No | El presupuesto y sus avisos no tienen coste. |
| Métricas estándar y registro de actividad | No | Métricas de plataforma y registro de actividad gratuitos. |

## Qué no puedo afirmar

- **No hay medida de ingesta ni factura.** Los 1, 5 y 20 GB/mes son supuestos.
- **No hay medidas de muestreo.** El límite de 5 trazas/s es el valor
  documentado por defecto del distro; el tope diario de 0,25 GB no está
  configurado en `infra/main.bicep`.
- **No hay conversión a euros.** Los precios son USD de la lista pública y el
  presupuesto está en euros.
- **No se ha probado el exportador en Azure.** Está implementado y cubierto por
  `ObservabilidadTests` en su lógica de registro condicional, pero no hay
  despliegue ni traza real desde el 28 de diciembre de 2026.
- **El escenario de 20 GB/mes no es una previsión**, solo un punto de la escala.

## Cómo se comprobaría si se despliega

- Consultar la tabla `Usage` de Log Analytics por `DataType` y `IsBillable`.
- Revisar la retención configurada y el tope diario en el portal.
- Repetir la consulta de precios a la Retail Prices API si cambia la región.
- Comparar el gasto real con el presupuesto de `presupuesto.bicep`.

## Fuentes

Consultadas el 12 de diciembre de 2026: [precios de Azure
Monitor](https://azure.microsoft.com/en-us/pricing/details/monitor/), [Azure
Retail Prices API](https://prices.azure.com/api/retail/prices), [costes de
Azure Monitor Logs](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/cost-logs),
[retención de datos](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/data-retention-configure),
[tope diario](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/daily-cap),
[planes de tabla](https://learn.microsoft.com/en-us/azure/azure-monitor/logs/logs-table-plans),
[muestreo en Application Insights](https://learn.microsoft.com/en-us/azure/azure-monitor/app/sampling)
y [presupuestos de Cost Management](https://learn.microsoft.com/en-us/azure/cost-management-billing/costs/tutorial-acm-create-budgets).
