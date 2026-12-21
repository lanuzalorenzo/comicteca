# 0018 — La Biblioteca de cómics es la fuente de verdad de la colección

**Fecha:** 21 de diciembre de 2026
**Estado:** Aceptada

## De qué iba

Hasta ahora Comicteca guarda a la vez dos cosas que no son lo mismo: lo que existe como publicación y lo que tengo en la estantería. Al dar de alta una serie o un tomo escribo título, editorial, número y edición, y esos datos pasan a ser la única verdad de la aplicación. Eso permite crear un tomo que no existe, repetir una serie con otro nombre, saltarse un número o inventar una edición; cuando lleguen los huecos y las novedades, se calcularán contra mis errores de tecleo y no contra lo publicado.

La aplicación necesita dos planos separados: una **Biblioteca de cómics** que dice qué publicaciones existen y una **Colección** que dice cuáles tengo. La Biblioteca es la fuente de verdad; la colección solo la referencia. Esta decisión fija ese modelo y elimina el alta libre de series y tomos que no existan en la Biblioteca. No se apoya en aplicaciones ni servicios de terceros: la Biblioteca es de Comicteca y se mantiene con datos propios.

## Qué decidí

1. **La fuente de verdad es la Biblioteca de cómics de Comicteca.** La Biblioteca es el catálogo canónico de colecciones, obras y ediciones de la aplicación: cada ficha tiene un identificador estable, título, editorial, colección, número, edición o formato y, cuando se conoce, EAN-13 normalizado (también si viene de un ISBN). No es la lista de lo que tengo: una ficha existe en la Biblioteca aunque no esté en mi colección, y una colección personal solo puede contener fichas que ya existen. La Biblioteca no es colaborativa ni se edita desde el alta de la colección.

2. **La Biblioteca se mantiene por un procedimiento aparte, no por el alta de tomos.** Las fichas se crean, corrigen o importan mediante un proceso de mantenimiento de la Biblioteca —carga inicial, importación validada y pantalla de administración—, separado de los casos de uso de la colección. Ese proceso comprueba duplicados, campos obligatorios y coherencia del número antes de guardar. Los endpoints y pantallas de la colección solo leen la Biblioteca y añaden referencias; no pueden crear ni modificar fichas. La primera carga del conjunto de demostración crea también sus fichas de Biblioteca, y la colección real se concilia contra la Biblioteca real. La carga inicial de la Biblioteca real se hace por ese mismo procedimiento con los datos de edición de la colección que el propietario valida ficha a ficha y con las correcciones que haga; no se importa de terceros y ninguna fila de la colección se da por buena sin pasar esas comprobaciones.

3. **Un tomo de la colección referencia una ficha de la Biblioteca; no la inventa.** El modelo separa dos planos:
   - **Ficha de Biblioteca:** la edición canónica. Es de solo lectura para la colección y para los clientes; solo cambia por el procedimiento de mantenimiento.
   - **Tomo en la colección:** la posesión de una ficha concreta. Su identidad de negocio es la referencia a la ficha; `Guid` sigue siendo la clave primaria técnica. No se crea sin referencia de Biblioteca y sus campos de catálogo se leen de la ficha y son de solo lectura en la web, Android y la API. La referencia a la ficha es única en la colección: un tomo por edición; dos copias serían un `Ejemplar` aparte. Dar de baja un tomo quita la posesión, no borra la ficha ni la Biblioteca.

4. **La clave canónica es la ficha de Biblioteca; el EAN-13 es la clave de búsqueda de la edición.** El identificador estable que se guarda es el de la ficha de Biblioteca. El EAN-13 normalizado sigue siendo el código de barras que identifica la edición y la vía rápida de búsqueda —tecleado o escaneado—, pero deja de ser obligatorio por sí solo: si la ficha existe y no trae código de barras, el tomo se puede añadir con la referencia; si lo trae, se guarda normalizado y es único entre los tomos. La ficha es la fuente del EAN: el `Tomo` guarda una copia derivada de solo lectura para la búsqueda exacta y el índice único, y el mantenimiento actualiza los tomos enlazados en la misma transacción cuando corrige o añade el código de una ficha. Un código que no resuelve a una ficha de Biblioteca no crea un tomo. Si hay discrepancia entre la ficha y la edición que tengo, se corrige la ficha por el procedimiento de mantenimiento o se elige la ficha correcta; no se duplica ni se inventa una edición desde la colección.

5. **El alta es añadir una ficha existente, no rellenar un formulario libre.** El flujo es: buscar en la Biblioteca por EAN/ISBN, título, colección, editorial o número; ver la ficha; confirmar «Lo tengo». Si no hay resultado, la aplicación lo dice y explica que esa publicación no está en la Biblioteca; no ofrece un alta manual local como alternativa ni crea un tomo huérfano. La ficha se incorpora a la Biblioteca por el procedimiento de mantenimiento y después se puede añadir. Un fallo o una ausencia de datos en la búsqueda tampoco abre un formulario libre: deja la operación para reintentar. En la colección ya existente, los tomos se pueden quitar; el alta nueva y la edición de campos de catálogo pasan por esta regla.

6. **Sin dependencias de terceros para la Biblioteca.** La aplicación no consulta aplicaciones, servicios ni catálogos externos para mantener la Biblioteca, dar de alta ni mostrar la colección. La Biblioteca vive en la base de datos de Comicteca, se lee desde la API y se prueba con datos propios; no se enlaza ni se copia el catálogo de otro. Las imágenes de portada no entran con esta decisión: si se quieren, se decide en un ADR aparte con su origen y sus límites.

7. **La colección existente se concilia, no se borra.** La colección real y el CSV de demostración actuales no tienen referencia de Biblioteca. Al implementar, cada fila se intenta resolver contra una ficha por EAN/ISBN y por título, editorial y número. Las confirmadas se enlazan a su ficha; las que no se puedan resolver no entran en el agregado `Tomo` —cuya referencia de Biblioteca es obligatoria— y se conservan en una cuarentena de solo lectura separada, visibles y marcadas como «sin conciliar», sin poder generar altas nuevas ni contar como Biblioteca. La migración crea el esquema de esa cuarentena; el caso de uso de conciliación resuelve cada fila y mueve allí las no resueltas, que no cumplen la invariante de `Tomo` y sirven para revisión y conciliación posterior. El conjunto inventado del repositorio añade las fichas de Biblioteca correspondientes a sus filas para que siga siendo un conjunto de demostración coherente. Las cifras de la colección real siguen sin publicarse.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Dejar el alta manual libre como hasta ahora | No depende de nada; sirve para cualquier edición rara | Permite tomos inexistentes, duplicados y erratas; huecos y novedades dejan de ser fiables; mezcla Biblioteca y posesión |
| Dar de alta un tomo si falta en la Biblioteca, con referencia vacía | Desbloquea ediciones raras o fanzines | Vuelve a crear un catálogo privado al margen de la Biblioteca; el usuario no distingue lo verificado de lo inventado y la cuarentena se llena de fichas fantasma |
| Depender de una aplicación o servicio de terceros como catálogo | No mantiene datos propios | Ata la aplicación a un tercero, a sus condiciones y a su disponibilidad; puede obligar a compartir datos o a exponer credenciales. Aquí no se usa |
| Construir un catálogo colaborativo abierto a otros usuarios | Crece con la comunidad | Está fuera del alcance desde el primer día; la aplicación es personal y la Biblioteca la mantiene el propietario |
| Guardar la Biblioteca dentro de las tablas de la colección | Menos tablas | Mezcla dos responsabilidades y vuelve a permitir que el alta de un tomo cree «Biblioteca» por accidente |
| Añadir solo validaciones de formato al alta actual | Cambio pequeño | No impide que el número o la edición no existan; no arregla la fuente de verdad |

## Qué gano y qué pierdo

- **Gano** que todo lo que hay en la colección existe en una Biblioteca mantenida y comprobable; que los huecos, las novedades y las series dejan de depender de cómo escribí un título; que la aplicación no mantiene un segundo catálogo al margen de la Biblioteca; y que no hay dependencias de terceros para la Biblioteca.
- **Pierdo** la comodidad de dar de alta un tomo que no esté en la Biblioteca sin pasar antes por el procedimiento de mantenimiento. Si un cómic no está, no entra en la colección hasta que se incorpore a la Biblioteca. También hay que conciliar la colección real y el CSV de demostración, añadir la Biblioteca al modelo y migrar los dos proveedores; y mantener la Biblioteca es trabajo del propietario.
- **Asumo** que la Biblioteca se puede mantener con datos propios sin convertir la aplicación en un catálogo colaborativo. No se publican cifras ni nombres de la colección real en este ADR.

## Qué falta por comprobar

1. **Modelo de la Biblioteca.** Definir en detalle la jerarquía —colección, obra y edición— y qué campos son obligatorios en una ficha, con pruebas de invariantes antes de migrar. Debe definir cómo representa ediciones especiales, tomos únicos y cambios de editorial; esas decisiones siguen abiertas en `AGENTS.md` y el modelo debe ser compatible con ellas sin partir una serie por accidente.
2. **Procedimiento y carga inicial de la Biblioteca.** Definir el formato de la importación validada y la pantalla de administración, siempre separados del alta de la colección y protegidos con la misma autenticación; probar duplicados y correcciones. Definir cómo se valida y carga la Biblioteca real desde los datos propios del propietario antes de conciliar la colección.
3. **Conciliación de la colección existente.** Definir el criterio de confirmación automática y el de cuarentena, y probarlo con el CSV inventado y con una copia local de la colección real que no salga del equipo.
4. **Portadas.** Las imágenes no entran con esta decisión; si se quieren portadas, se decide en un ADR aparte con su origen y sus límites.
5. **Lector de códigos.** Se mantiene lo que fija el [ADR 0015](0015-isbn-ean-alta-asistida.md): la cámara lee el EAN en web y Android en la etapa 3, sin crear nada por sí sola y con la misma búsqueda en la Biblioteca. La elección de librería y las pruebas en dispositivo real siguen pendientes.
