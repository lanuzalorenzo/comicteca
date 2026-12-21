# 0016 — Capas y DDD pragmático para la colección

**Fecha:** 21 de diciembre de 2026
**Estado:** Aceptada

## De qué iba

La aplicación nació con una separación de proyectos razonable: `Domain`, `Application`, `Infrastructure`, `Infrastructure.SqlServer`, `Api`, `Client`, `Web`, `App.Core` y `App`. El alta por ISBN o EAN añade una fuente externa y una operación de negocio nueva, y ahí es fácil mezclar capas: meter HTTP o XML en el dominio, dejar que un endpoint hable con EF, o repartir la validación del código entre la web, Android y la API. Este ADR fija las reglas para que el evolutivo no rompa la separación y para no convertir DDD en ceremonia.

La aplicación tiene un solo contexto delimitado: la colección personal de cómics. El catálogo de la BNE, Open Library o cualquier otra fuente es un sistema externo, no forma parte del dominio; se consume a través de un puerto y se traduce a una propuesta propia.

## Qué decidí

1. **Se mantienen los proyectos actuales.** No se crean capas ni proyectos nuevos. La regla de dependencias sigue siendo `Domain ← Application ← Infrastructure ← Api`; `Client` es el contrato compartido por la web y `App.Core`, y `Web`, `App.Core` y `App` son presentación. `Infrastructure.SqlServer` contiene las migraciones y la configuración del proveedor.

2. **El dominio tiene las reglas y no conoce la infraestructura.** `Serie` sigue siendo el agregado y `Tomo` una entidad suya con identidad propia. El código del tomo se modela como objeto de valor `CodigoEan` en `Domain`, que exige un EAN-13 válido con dígito de control; la conversión de lo que teclea o escanea el usuario —espacios, guiones, ISBN-10 y UPC-A— vive en `Comicteca.Client`, como fija el ADR 0015, y el `Guid` sigue siendo la clave primaria y el EAN es la clave natural única. `Domain` no referencia EF Core, HTTP, BNE ni Open Library. La unicidad del EAN entre tomos es una invariante que cruza agregados: se comprueba en la aplicación y se garantiza con el índice único de la base.

3. **La aplicación orquesta casos de uso, no consulta tablas ni APIs.** `Application` contiene los casos de uso —buscar un tomo por código, proponer un alta a partir de un código, confirmar el alta, editar el código de un tomo— y los puertos. Los puertos actuales de lectura y escritura se mantienen; se añade `IBuscadorCatalogo`, que devuelve una `PropuestaAltaDto` propia con los campos del modelo y la atribución de la fuente como texto. `Application` no conoce MARC, JSON, `HttpClient`, tipos ni lógica específicos de proveedor; solo depende de `Domain`.

4. **La infraestructura implementa los puertos.** `Infrastructure` contiene EF Core, los adaptadores de lectura y escritura, la carga del CSV y los adaptadores de catálogo. El adaptador de BNE traduce MARCXML a `PropuestaAltaDto`; el de Open Library traduce JSON; un buscador compuesto los prueba en el orden BNE → Open Library y devuelve la primera propuesta utilizable —al menos título y atribución; los campos que falten quedan vacíos para que el usuario los complete—. Si una fuente no encuentra el código, falla o no trae una propuesta utilizable, prueba la siguiente; si ninguna sirve, el puerto devuelve «sin propuesta» y el alta manual sigue funcionando. Los tiempos de espera, reintentos, errores de red y el parseo viven aquí. Nada de eso conoce las reglas de negocio.

5. **La API es el punto de composición.** `Api` registra las implementaciones, expone endpoints finos y aplica autenticación, validación y ProblemDetails. Los endpoints no contienen reglas de dominio ni usan EF directamente; el arranque aplica migraciones y siembra el CSV con el contexto, como ya hace hoy. Tampoco llaman directamente a una fuente externa: pasan por los casos de uso. La web y Android llaman a la API y nunca a BNE u Open Library. La cámara y el lector de códigos son presentación: viven en `Comicteca.Web` y `Comicteca.App`, devuelven el texto leído a `Comicteca.Client` para normalizar y validar, y nunca envían imagen ni vídeo al servidor; `Domain` y `Application` no conocen la cámara.

6. **El contrato compartido no es dominio.** `Comicteca.Client` contiene DTOs, rutas, formato y validación de entrada para web y Android; no expone entidades ni puertos del servidor. La API referencia `Comicteca.Client` para usar la misma conversión del código en la entrada, sin duplicar la conversión; la validación de la interfaz y la invariante del dominio comparten el mismo criterio, con `CodigoEan` como autoridad final.

7. **DDD suficiente, sin adornos.** Se usan agregado, entidad, objeto de valor, puertos y adaptadores donde hay una regla o un borde que aislar. No se añaden repositorios genéricos, capas vacías, MediatR, CQRS ni eventos de dominio mientras no resuelvan un problema real. El modelo no es anémico: las invariantes del tomo y del código viven en `Domain`, no en el endpoint ni en el DTO.

8. **Las pruebas siguen las capas.** `Domain` se prueba con invariantes; `Application` con puertos falsos; `Infrastructure` con respuestas HTTP simuladas y MARC/JSON de ejemplo, sin salir a la red en el CI; la API con pruebas de contrato; web y Android con sus pruebas de cliente y de interfaz. El puerto de catálogo permite probar el alta asistida sin depender de la BNE ni de Open Library.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Dejar la lógica en los endpoints y en `Infrastructure` | Menos archivos y menos ceremonia | Mezcla negocio con HTTP y EF; el alta por EAN acabaría con reglas repartidas entre API, web y Android |
| Crear un proyecto nuevo para el catálogo o para casos de uso | Separación aparente | Añade proyectos sin una necesidad real; los puertos en `Application` y los adaptadores en `Infrastructure` ya aíslan el borde |
| Separar `Tomo` en otro agregado desde ahora | Operaciones de tomo más independientes | Rompe el agregado actual y duplica la gestión de la serie; la búsqueda por EAN es una consulta de lectura y la unicidad se garantiza en la base. Se separa cuando el caso lo pida |
| Repositorio genérico y MediatR | Aspecto de arquitectura empresarial | No resuelve nada que los puertos actuales no cubran y añade indirección para un equipo de una persona |
| Que el dominio conozca el código de la BNE o el JSON de Open Library | Menos traducciones | Acopla el negocio a un proveedor y hace que cambiar de fuente afecte al modelo |

## Qué gano y qué pierdo

- **Gano** un evolutivo que se puede implementar y probar por capas, cambiar de fuente externa sin tocar el dominio y mantener web y Android con el mismo contrato. La etapa 1 se puede cerrar sin ninguna fuente externa.
- **Pierdo** algo de inmediatez: hay que definir el puerto, el DTO de propuesta y los adaptadores antes de que la pantalla tenga datos automáticos. No es trabajo perdido: es lo que permite que la BNE o Open Library sean intercambiables y que el CI no dependa de internet.
- **Asumo** que el agregado `Serie` con `Tomo` sigue siendo suficiente. Si el uso diario pide editar tomos sin cargar la serie o separar su ciclo de vida, se revisa el agregado con un ADR nuevo.
