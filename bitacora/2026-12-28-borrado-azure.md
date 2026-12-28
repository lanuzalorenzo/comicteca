# 28 de diciembre de 2026 — Retirada de los recursos de Azure

Entrada ligada al [ADR 0022](../docs/adr/0022-migracion-a-docker-local.md), a [`docs/migracion-local.md`](../docs/migracion-local.md) y a la [bitácora de la migración](2026-12-27-migracion-local.md). Cierra la retirada de Azure que quedó pendiente el 27 de diciembre de 2026 sin publicar nombres, identificadores ni datos de la colección real.

## Qué se hizo

- **Inventario:** desde una sesión autenticada de Azure Management se comprobó que la suscripción solo tenía un grupo de recursos de Comicteca con los recursos de la fase 2: Static Web Apps, Container Apps, entorno, Azure SQL, Log Analytics y dos identidades administradas.
- **Presupuesto:** se localizó y borró el presupuesto mensual de la suscripción que había creado el mismo despliegue.
- **Grupo de recursos:** se borró el grupo completo y se esperó hasta que Azure confirmó su desaparición.
- **Despliegue:** se eliminó también el registro histórico del despliegue a nivel de suscripción asociado al presupuesto.
- **Evidencia privada:** las consultas y sus resultados se guardaron fuera de Git; en el repositorio solo queda este resumen sin identificadores.

## Resultado observado

- Presupuesto de Comicteca: borrado y comprobado (404).
- Grupo de recursos de Comicteca: borrado y comprobado (404); el borrado tardó más de 20 minutos por el entorno de Container Apps.
- Registro de despliegue de la suscripción: borrado y comprobado (404).
- Comprobación final: cero recursos con `comicteca` en la suscripción; no queda ningún grupo de recursos de Comicteca ni presupuesto asociado.
- No se tocó la infraestructura de red de Azure ni ningún recurso ajeno al proyecto. No se guardaron credenciales en Git.
