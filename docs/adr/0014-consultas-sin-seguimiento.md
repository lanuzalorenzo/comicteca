# 0014 — Consultas sin seguimiento y escrituras con seguimiento

**Fecha:** 12 de diciembre de 2026
**Estado:** Aceptada (implementada y verificada en local)

## De qué iba

EF Core sigue por defecto las entidades que lee: las guarda en el `ChangeTracker` para detectar cambios antes de un `SaveChangesAsync`. Ese seguimiento es necesario cuando la entidad se va a modificar o borrar, pero en una lectura que solo alimenta un DTO es memoria y trabajo que nadie aprovecha. Con el catálogo, el listado y la auditoría creciendo, la diferencia se nota en cada petición.

La trampa no está en leer sin seguimiento, sino en reutilizar esa lectura dentro de una escritura. Una entidad cargada con `AsNoTracking` no está en el `ChangeTracker`; si se modifica y se llama a `SaveChangesAsync`, el método puede devolver `0` y completar sin actualizar nada. No lanza una excepción: parece que guardó. Por eso la decisión no puede ser «poner `AsNoTracking` en todas partes», sino separar con claridad las consultas de lectura de los flujos que escriben.

## Qué decidí

1. **Lecturas puras con `AsNoTracking`.** Los listados, el detalle, la auditoría y las comprobaciones de existencia que no van a modificar una entidad se leen sin seguimiento. En este repo son `EfSerieReader.ListarAsync` (`src/Comicteca.Infrastructure/EfSerieReader.cs`, lectura paginada desde el ADR 0017), `EfSerieReader.ObtenerAsync` (`src/Comicteca.Infrastructure/EfSerieReader.cs`), `EfAuditoriaReader.ListarAsync` (`src/Comicteca.Infrastructure/EfAuditoriaReader.cs:11-27`), las comprobaciones de existencia de `EfSerieWriter.CrearSerieAsync` (`src/Comicteca.Infrastructure/EfSerieWriter.cs:13-15` y `src/Comicteca.Infrastructure/EfSerieWriter.cs:32-34`) y `CsvSeeder.SembrarAsync` (`src/Comicteca.Infrastructure/CsvSeeder.cs:17`). En las comprobaciones de existencia el efecto es explícito más que medible, porque una consulta escalar no materializa entidades; se deja así para que la intención se lea en el código.
2. **Escrituras con seguimiento.** Las cargas que terminan en `SaveChangesAsync` conservan el seguimiento: `BorrarSerieAsync` necesita la serie y sus tomos para que el interceptor de auditoría cuente la cascada (`src/Comicteca.Infrastructure/EfSerieWriter.cs:51-53`), `AgregarTomoAsync` carga la serie para añadir el tomo al agregado (`src/Comicteca.Infrastructure/EfSerieWriter.cs:76-78`) y `BorrarTomoAsync` carga el tomo que después elimina (`src/Comicteca.Infrastructure/EfSerieWriter.cs:93-95`). Ninguna de esas consultas lleva `AsNoTracking`.
3. **Un lector no alimenta a un escritor.** `ISerieWriter` no consume entidades de `ISerieReader`; cuando necesita una serie, la vuelve a cargar desde el `DbContext` con seguimiento. Los lectores devuelven DTO, no entidades, así que no hay una entidad sin seguimiento esperando a que alguien la guarde por error.
4. **En una actualización, 0 filas es un fallo.** Si una actualización de una entidad ya cargada no afecta a ninguna fila, no se guardó lo que se creía y se trata como error. No es el mismo caso que un `SaveChangesAsync` sin cambios pendientes, que puede devolver `0` legítimamente, ni el de la siembra de un CSV sin filas, que no tiene nada que insertar. La trampa que se evita es modificar una entidad leída sin seguimiento y confundir ese `0` con un éxito.

## Qué otras opciones tenía

- **`QueryTrackingBehavior.NoTracking` global en `AddDbContext`.** Es la opción más corta, pero obliga a poner `AsTracking` en cada escritura y deja la corrección al olvido: una carga de escritura sin la marca falla en silencio, que es justo la trampa que quiero evitar.
- **`AsNoTracking` en todas las consultas.** Rompe las bajas y el alta de tomos: las entidades no estarían seguidas y `SaveChangesAsync` no vería los cambios.
- **No usar `AsNoTracking` en ningún sitio.** Es el comportamiento por defecto y funciona, pero mantiene vivo en memoria un seguimiento que los DTO no necesitan.
- **Adjuntar con `Update` una entidad leída sin seguimiento.** Guarda, pero puede sobrescribir columnas que no se querían tocar y no conserva la comprobación de concurrencia de una carga seguida. Se descarta.

## Qué gano y qué pierdo

Gano lecturas más baratas y un reparto explícito: quien lee para mostrar no paga seguimiento; quien escribe lo conserva. Los DTO siguen siendo la frontera y las pruebas de contrato comprueban el resultado persistido, no solo el código HTTP.

Pierdo la comodidad de que cualquier entidad leída pueda modificarse y guardarse sin pensar. A cambio, el código dice en cada consulta para qué sirve. La trampa queda documentada y probada: `tests/Comicteca.Tests/ConsultaSinSeguimientoTests.cs` comprueba que una lectura deja el `ChangeTracker` vacío y que un alta nueva y un tomo añadido a una serie existente dejan la entidad seguida y el cambio persistido.

## Cómo se comprueba

En local, con los comandos de `AGENTS.md` §Verificación: `dotnet build Comicteca.slnx -c Release -warnaserror`, `dotnet test Comicteca.slnx -c Release --no-build`, `dotnet format Comicteca.slnx --verify-no-changes --no-restore` y `gitleaks detect --source . --redact --verbose --exit-code 2`. Las pruebas nuevas están en `tests/Comicteca.Tests/ConsultaSinSeguimientoTests.cs`; el resto de la suite de contrato sigue comprobando que el alta, el listado y la baja se ven por la API.
