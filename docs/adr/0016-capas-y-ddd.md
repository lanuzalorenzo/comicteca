# 0016 — Capas y DDD pragmático para la colección

**Fecha:** 21 de diciembre de 2026 (revisado el 27 de diciembre de 2026)
**Estado:** Aceptada

## De qué iba

El modelo canónico del [ADR 0020](0020-catalogo-canonico-y-estados-de-cuenta.md) separa el Catálogo de la cuenta y añade búsqueda por EAN/ISBN, mantenimiento, conciliación y cuarentena. Había que decidir cuánta estructura de capas y DDD aplicar sin convertir una aplicación personal en una ceremonia de proyectos y abstracciones.

## Qué decidí

1. **Cuatro capas con dependencias hacia dentro.** `Domain` no depende de nada; `Application` declara casos de uso y puertos; `Infrastructure` implementa persistencia SQLite y adaptadores; `Api` expone HTTP y traduce errores. `Client` es el contrato compartido con web y Android, no una capa del servidor.
2. **DDD suficiente, sin adornos.** Se usan agregados, entidades, objetos de valor, puertos y adaptadores donde hay una regla que aislar (`CodigoEan`, `AsociacionCuenta`, `FichaBiblioteca`). No se añaden repositorios genéricos, capas vacías, MediatR, CQRS ni eventos de dominio mientras no resuelvan un problema real.
3. **Las invariantes viven en `Domain`.** Los estados `Tengo` y `Leido` de la asociación, el rechazo de `false/false`, el código normalizado y las reglas de la ficha se prueban en el dominio. La API traduce `ArgumentException` a 400 y `KeyNotFoundException` a 404 sin duplicar la validación.
4. **El contrato compartido no es dominio.** `Comicteca.Client` contiene DTOs, rutas, formato y validación de entrada para los clientes; no expone entidades ni puertos del servidor. La API referencia `Comicteca.Client` para usar la misma conversión del código en la entrada. Los DTOs de ficha son de lectura; la cuenta solo envía estados y referencias.
5. **Las pruebas siguen las capas.** `Domain` con invariantes; `Application` con puertos falsos; `Infrastructure` con SQLite temporal y casos de conciliación; `Api` con pruebas de contrato; web y Android con sus pruebas de cliente, núcleo e interfaz.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Dejar la lógica en endpoints e `Infrastructure` | Menos archivos | Mezcla negocio con HTTP y EF; las reglas de estados y códigos acabarían repartidas entre API, web y Android |
| Un proyecto por caso de uso | Separación aparente | Añade proyectos sin necesidad real; los puertos en `Application` y los adaptadores en `Infrastructure` ya aíslan el borde |
| Guardar el Catálogo editable desde la cuenta | Modelo más simple | Vuelve a mezclar Catálogo y cuenta y permite fichas inventadas desde la cuenta; el ADR 0020 lo descarta |
| Repositorio genérico y MediatR | Aspecto empresarial | No resuelve nada que los puertos actuales no cubran y añade indirección para una persona |

## Qué gano y qué pierdo

- **Gano** reglas en un solo sitio, pruebas por capa y un contrato compartido entre web y Android. El Catálogo se mantiene separado de la cuenta y la cuenta solo asocia fichas existentes.
- **Pierdo** inmediatez: hay que definir el modelo, los puertos y el DTO antes de que la pantalla reciba datos. Es lo que mantiene separadas la posesión, la lectura y la presentación.
- **Asumo** que `AsociacionCuenta` y la ficha local son suficientes para el uso personal. Si el uso diario pide guardar ejemplares físicos o progreso de lectura, se modela aparte con un ADR nuevo.
