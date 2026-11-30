# 29 de noviembre de 2026 — La copia de Azure SQL se restaura y se cuenta

Entrada ligada al [ADR 0011](../docs/adr/0011-auditoria-y-respaldo.md) y a la tabla de [capacidades](../docs/capacidades.md). El motivo de cada cambio va en el commit; aquí queda lo que se vio funcionar.

## Resultado observado

- `az sql db restore` llevó la base de la aplicación a un punto en el tiempo de ese mismo día en una base nueva del mismo servidor: `Online`, `GP_S_Gen5_2`, sin tocar la base viva.
- La consulta de recuento, con `Microsoft.Data.SqlClient` y el token de Entra de `az account get-access-token`, devolvió **exactamente el mismo número de series, tomos y auditoría** que la base viva. Los números no se escriben aquí: son la colección real y no se publican.
- Se lanzaron tres restauraciones al no ver la base de inmediato; las tres terminaron `Online` y las tres se borraron. Al relanzar una mientras la anterior seguía creándose, Azure respondió `DatabaseNameInUse`: hay que esperar a que la base aparezca antes de repetir. Al terminar, el servidor quedó con `master` y la base de la aplicación.
- De paso se confirmó lo que la fase 2 exige de la base: el auto-pausado de la oferta gratuita, la retención de siete días, la redundancia local, la autenticación solo con Entra ID y el contenedor de la API sin secretos, con las dos cadenas por identidad gestionada y `Pooling=False`.
- La regla de cortafuegos que permitió la consulta desde este equipo ya existía en el servidor y no se abrió nada nuevo. No estaba en `infra/main.bicep`, que solo declara `AllowAzureServices`; la deriva se cerró el 30 de noviembre de 2026 retirándola, y el cortafuegos quedó como la plantilla lo describe. `docs/pruebas.md` deja el ciclo de abrir y borrar una regla temporal para repetir la consulta.

## Qué cierra

La parte de Azure del rastro y la copia restaurable: la copia automática de la plataforma se restaura y devuelve las mismas filas, que es la condición que el ADR 0011 había dejado escrita sin cumplir. Con eso la base del despliegue queda cerrada salvo la factura, que se mide con el mes terminado.

## Qué queda abierto

- La captura de facturación del mes en 0 €, que es lo único que le falta a la fase 2.
- La copia programada de SQLite en local, fuera de alcance por escrito en el ADR 0011.
- El cliente Android, que sigue en **Parcial**: le faltan el login con la cuenta real y la prueba en un móvil físico.
