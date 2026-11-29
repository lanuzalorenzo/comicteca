# 29 de noviembre de 2026 — La sesión real escribe desde la web publicada

Entrada ligada al [ADR 0003](../docs/adr/0003-hospedaje-de-la-api.md) y a la tabla de [capacidades](../docs/capacidades.md). El motivo de cada cambio va en el commit; aquí queda lo que se vio funcionar.

## Resultado observado

- `scripts/comprobar-swa.sh` volvió a medir la dirección publicada: **19 comprobaciones, 0 fallos** (cabeceras, CSP con el origen de la API, hash del script en línea, fallback y `/_framework/`).
- La API respondió 200 en `/health`, 401 en `/api/series` sin token y 204 en el preflight desde el origen de SWA; un origen desconocido no recibe `Access-Control-Allow-Origin`.
- Con la cuenta permitida, desde `https://proud-river-088fa220f.3.azurestaticapps.net`: alta de una serie de prueba **201**, alta de un tomo **201**, baja del tomo **204** y baja de la serie **204**. Las capturas de la lista, el alta y la red se conservan fuera del repositorio porque llevan la cuenta y el recuento de la colección.
- La auditoría deja la cuenta de la sesión en las cuatro escrituras; se comprobó a mano, sin captura conservada.

## Qué cierra

- La sesión real era el paso que no se puede automatizar sin la cuenta del propietario. La web publicada lee y escribe; el estado de cada artefacto queda en la tabla de capacidades.
- El despliegue sigue **Parcial**: falta la factura del mes en 0 €.

## Qué queda abierto

- La captura de facturación del mes en 0 €.
- Entre las filas que no están en Validado quedan la búsqueda, la vista móvil y la de escritorio, el ensayo local con contenedores, la instalación como aplicación, el despliegue por la factura, el aviso de novedades, varias personas con su cuenta y el cliente Android, al que le faltan el login con la cuenta real y la prueba en un móvil físico.
