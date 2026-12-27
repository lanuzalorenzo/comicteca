# 0014 — Consultas sin seguimiento y escrituras con seguimiento

**Fecha:** 12 de diciembre de 2026
**Estado:** Aceptada (implementada y verificada en local el 12 de diciembre de 2026)

## De qué iba

Las lecturas de la API cargaban entidades del dominio con el `ChangeTracker` de EF Core activo aunque solo fueran a proyectarse a DTOs. Eso añadía memoria, tiempo y riesgo de que un lector dejara entidades adjuntas en el contexto de una petición posterior.

## Qué decidí

1. **Toda lectura va con `AsNoTracking()`** (o con proyección directa a DTO) y no deja entidades en el `ChangeTracker`.
2. **Las escrituras van con seguimiento** porque necesitan el interceptor de auditoría y las reglas de concurrencia del dominio.
3. **Cada operación usa una conexión acotada.** Los lectores abren y cierran su conexión dentro de la lectura; no se mantienen conexiones abiertas entre peticiones. `LecturaEnUnaConexionTests` y `PresupuestoDeConexiones` comprueban con SQLite (`Pooling=False`) que las lecturas abren y cierran una sola conexión con varias consultas o un solo comando cuando corresponde, y que la cierran ante fallo o cancelación.
4. **Los DTOs de lectura son sellados y sin setters mutables**; las pruebas de invariantes comprueban que no exponen tipos del dominio y que `IBibliotecaReader` solo declara lecturas.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Dejar el seguimiento activado | Menos código en los lectores | Memoria innecesaria y entidades adjuntas que pueden filtrarse entre operaciones |
| Un contexto por consulta sin control | Aislado por defecto | Más conexiones de las necesarias; las pruebas de presupuesto vigilan que no crezca |
| Dapper o SQL a mano | Control total | El modelo es pequeño y EF ya cubre el mapeo y las migraciones |

## Qué gano y qué pierdo

- **Gano** lecturas más ligeras, sin estado residual y con un presupuesto de conexiones comprobado.
- **Pierdo** algo de comodidad cuando una lectura necesita una entidad para escribir después: hay que consultarla de nuevo con seguimiento. Es explícito y preferible a arrastrar estado.
