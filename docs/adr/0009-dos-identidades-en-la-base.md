# 0009 — La base con dos identidades: el esquema no lo cambia el servicio

**Fecha:** 16 de noviembre de 2026
**Actualizado:** 28 de diciembre de 2026
**Estado:** Aceptada (SQLite es el proveedor local por defecto; SQL Server está preparado y sin desplegar)

## De qué iba

La API arrancaba con una sola cadena, `ConnectionStrings:Comicteca`, y aplicaba
las migraciones con ella. En SQLite da igual, porque no hay usuarios y los
permisos son del archivo. En SQL Server no: el usuario que escribe la colección
era también el que podía crear y borrar tablas, y un fallo de inyección o una
credencial filtrada del servicio llegarían con permiso para tirar el esquema.

## Qué se decidió

Dos identidades, y la API no cae en la cómoda:

- **`ConnectionStrings:ComictecaMigraciones`**, obligatoria cuando
  `Datos:Proveedor` es `SqlServer`. La usa solo el paso de migraciones, en su
  propio `DbContext` (`Api/Migraciones.cs`), que se construye y se destruye
  dentro de ese paso. El contexto que atiende las peticiones nunca la ve.
- **`ConnectionStrings:Comicteca`**, la del servicio: en el ensayo tiene
  `db_datareader` y `db_datawriter`; lee y escribe, no cambia el esquema. El
  proveedor se elige con `Datos:Proveedor` (`Sqlite` por defecto o `SqlServer`);
  un valor desconocido detiene el arranque.
- **El historial de migraciones es del migrador.** `db_datawriter` alcanzaría
  `__EFMigrationsHistory`, y con eso la aplicación podría marcar como aplicada
  una migración que no lo está o borrar una fila y dejar la API sin arrancar en
  el siguiente reinicio. `docker/mssql/preparar.sql` crea los usuarios y roles;
  `scripts/comicteca-bd` aplica después de migrar el `DENY INSERT, UPDATE, DELETE`
  sobre `__EFMigrationsHistory` y el `DENY DELETE, UPDATE` sobre `Auditoria`.
  En Azure SQL ese mismo `DENY` es un paso manual único tras la primera
  migración, documentado en `infra/README.md`. `Migraciones.cs` solo aplica el
  esquema.
- **Sin cadena de migraciones y con SQL Server, el arranque falla** nombrando el
  valor que falta, igual que el resto de la configuración obligatoria. En SQLite
  la clave se ignora: no hay usuarios y las dos cadenas son la misma.
- **Las migraciones de SQL Server viven en `Comicteca.Infrastructure.SqlServer`**
  con su instantánea y sus cinco pasos hasta `AsociacionesCuenta`. La cadena de
  SQLite sigue en `Comicteca.Infrastructure`. Las pruebas comprueban que no hay
  cambios de modelo pendientes en ninguno de los dos proveedores.

## Qué otras opciones había

- **Un solo usuario con DDL.** Convierte cualquier escritura comprometida en una
  pérdida de esquema.
- **Aplicar las migraciones a mano y que la API no migre nunca.** Es el modelo
  más limpio para un servicio desplegado, pero obliga a un paso fuera de la pila
  y el ensayo no tiene un trabajo de inicialización aparte. La API migra con la
  identidad de migraciones; cuando exista ese trabajo, la cadena se le da solo a
  él.
- **Ceder el DDL al usuario de la aplicación y confiar en un `DENY` de
  `CREATE TABLE`.** Es lo mismo con más pasos y sin la mitad de la ventaja.

## Qué gano y qué pierdo

Gano que el usuario del servicio no pueda crear ni borrar el esquema y que el
ensayo lo demuestre con un `CREATE TABLE` rechazado por permisos. Pierdo que la
API conozca las dos cadenas mientras migra al arrancar: el paso corre en el
mismo proceso, así que la credencial con DDL está en su configuración. La
separación protege del uso, no de la lectura; se cierra cuando las migraciones
salgan de la API.

## Cómo se comprueba

- `ProveedorTests`: proveedor por defecto SQLite; `SqlServer` exige cadena;
  `ComictecaMigraciones` es obligatoria con SQL Server; el diseño de SQL Server
  no tiene cambios de modelo pendientes y sus migraciones aplican en la base de
  prueba.
- `scripts/comicteca-bd` levanta SQL Server 2025 en un contenedor desechable
  (imagen configurable con `COMICTECA_MSSQL_IMAGE`) con un certificado propio
  para `Encrypt=Strict`, crea `comicteca_migra` con `db_owner` y `comicteca_app`
  con `db_datareader` y `db_datawriter`, arranca la API con el emisor OIDC de
  prueba y comprueba que sin `ComictecaMigraciones` no arranca, que el esquema
  lo aplica el migrador, que el usuario limitado no puede crear tablas ni
  escribir en el historial ni en `Auditoria`. El ensayo se ejecuta a mano en
  local con Docker y no en el CI.

## Qué no cambia

- El proveedor por defecto es SQLite y la pila local no cambia.
- Azure SQL no está desplegado desde el 28 de diciembre de 2026: la plantilla
  está preparada y sin desplegar ([ADR 0023](0023-autenticacion-doble-modo-y-azure-preparado.md)).
- El esquema se escribe con migraciones de EF Core; no se edita la base a mano.
