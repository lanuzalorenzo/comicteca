# 0011 — Rastro de cada escritura y copia que se puede restaurar

**Fecha:** 18 de noviembre de 2026 (revisada el 27 de diciembre de 2026 para la pila local)
**Estado:** Aceptada (implementada y probada en local el 27 de diciembre de 2026)

## De qué iba

El [modelo de amenaza](../modelo-de-amenaza.md) dejaba dos huecos:

- **Nadie sabía quién dio de alta o de baja qué.** La API escribía sin guardar la fecha ni la cuenta que hizo el cambio. Si desaparecía una ficha no había forma de saber desde dónde se borró.
- **La única copia de la colección era manual y no se había restaurado nunca.** Sin una prueba de restauración no se puede afirmar que la copia sirva.

La tentación era añadir un log de texto alrededor de cada endpoint. Eso registra la petición, no el dato: si el guardado falla después, el log miente; si el borrado arrastra filas, el log no las ve. El rastro tiene que ir donde va el cambio.

## Qué decidí

1. **El rastro es una tabla del propio modelo y se escribe en la misma transacción que el cambio.** `Auditoria` guarda `Id`, `FechaUtc`, `Operacion`, `Entidad`, `EntidadId`, referencias heredadas cuando aplican, `Detalle`, `Cuenta` y `Origen`. Si el cambio se deshace, la fila se deshace con él.
2. **Lo escribe un interceptor de `SaveChanges`, no cada escritor.** `AuditoriaInterceptor` recorre el `ChangeTracker` y convierte altas, cambios y bajas en filas; cubre cualquier camino que guarde por EF y evita olvidos en métodos nuevos.
3. **La cuenta la pone el servidor, nunca el cuerpo de la petición.** El puerto `IIdentidadDeLaEscritura` devuelve la cuenta de la sesión; en local es la cuenta fija `propietario`. La siembra del CSV deja rastro con `Origen = sistema` y cuenta vacía.
4. **La auditoría se lee por API acotada.** `GET /api/auditoria` exige autenticación y un límite de filas; no se expone sin clave.
5. **La copia sale del volumen Docker y vive fuera de Git.** `scripts/comicteca-copia` detiene la API un momento, consolida SQLite con su API de respaldo, comprueba `PRAGMA integrity_check` y escribe una copia UTC con permisos `0600` en una carpeta `0700` fuera del repositorio.
6. **La restauración se prueba, no se supone.** `scripts/comicteca-probar-restauracion` restaura una copia en un volumen Docker limpio y compara integridad, número de filas y huella SHA-256 de cada tabla con la base viva. `scripts/comicteca-restaura` valida la copia y reemplaza la base del volumen con confirmación explícita.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Un log de texto por petición | Fácil de añadir | No es transaccional y no ve cascadas ni cambios por EF |
| Copias automáticas de la plataforma | Sin scripts | Ya no hay plataforma en la nube; la copia local debe estar probada y documentada |
| Copiar el archivo SQLite con `cp` mientras la API escribe | Rápido | Puede copiar un estado inconsistente con WAL; se consolida con la API de respaldo o con la API detenida |
| Copia dentro del repositorio | Cómoda | Riesgo de publicar datos reales; las copias van fuera de Git con permisos privados |

## Qué gano y qué pierdo

- **Gano** trazabilidad de cada escritura en la misma transacción y una copia cuya restauración está comprobada tabla a tabla, sin nube ni credenciales externas.
- **Pierdo** la copia gestionada y automática: la copia se lanza con un script y hay que guardarla fuera del equipo para no depender de un solo disco. La copia programada con retención sigue pendiente.
- **Asumo** que la copia en `$HOME/copias/comicteca` tiene el mismo nivel de confianza que el equipo; para una copia externa hay que copiarla a un destino privado con los mismos permisos.

## Cómo se comprueba

- Pruebas de contrato de auditoría en `Comicteca.Tests` (altas, cambios y bajas con cuenta local; lectura acotada).
- `scripts/comicteca-copia` + `scripts/comicteca-probar-restauracion` ejecutados el 27 de diciembre de 2026: copia `0600` en carpeta `0700`, integridad correcta y todas las tablas coincidentes.
- `scripts/comicteca-restaura` ejecutado con la copia y `--si`, seguido de `/health` y `/api/mi-coleccion`.
- El detalle del procedimiento y la retención están en [`docs/pruebas.md`](../pruebas.md) y en [`docs/datos.md`](../datos.md).
