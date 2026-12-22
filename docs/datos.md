# Los datos: de dónde salen y qué puedo afirmar

`data/coleccion.csv` es un conjunto inventado: veinte series que no existen, con la misma forma que una exportación de mi colección. Está en el repositorio como conjunto de demostración, para enseñar la aplicación con datos que no son míos. La colección real, exportada el 3 de noviembre de 2026, no está en la copia actual ni en el historial alcanzable —se reescribió para retirarla—: se carga con `Datos__RutaCsv` y, desde el 2026-11-28, está en la instancia de Azure. Sus cifras no se publican. La idea es la misma que con la colección de verdad: una lista de la compra no dice lo que hay en la nevera, y un CSV no dice lo que hay en la estantería hasta que lo compruebo.

## Qué guarda el archivo

Tiene cuatro columnas: serie, editorial, número y edición. La conciliación admite además una quinta columna opcional `Codigo` con el EAN/ISBN de la fila; el conjunto de demostración no la incluye.

| Campo | Para qué sirve |
|---|---|
| Serie | Agrupa los tomos y da el título |
| Editorial | Filtra y ordena |
| Número | Ordena y permite ver huecos |
| Edición | Formato de la edición; solo informa |

## Qué no guarda, y por qué

- **Identificadores y direcciones de la web de origen:** no me sirven y no quiero redistribuirlos.
- **Fechas de compra y de lectura:** no las uso, así que no las guardo.
- **Idioma:** todos los tomos están en español; una columna que siempre dice lo mismo no informa.
- **Portadas y precios:** las imágenes no son mías y el precio cambia.

## Lo que hay en el archivo

Cifras contadas sobre `data/coleccion.csv` el 3 de noviembre de 2026.

| Dato | Valor |
|---|---|
| Filas | 65 |
| Series | 20 |
| Editoriales | 5 |
| Filas sin número | 4 |

| Editorial | Filas |
|---|---|
| Sello Anexo | 21 |
| Editorial Bruma | 13 |
| Ediciones Quimera | 11 |
| Cómic Nova | 10 |
| Tusitala | 10 |

## Qué significan esas cifras

- **65 filas** son filas del archivo inventado, no cómics contados en ninguna estantería.
- **20 series** cuentan cada edición especial como una serie. Es cómo está decidido el modelo, no un dato de catálogo.
- **Sin huecos internos:** el conjunto está construido así a propósito, para que cada serie numerada se vea como un rango contiguo. La detección de huecos contra lo publicado es la fase de novedades y todavía no existe.

## Lo que reproduce a propósito

El conjunto reproduce algunos casos raros que ya conocía, para que la interfaz se pruebe contra ellos:

- **Una edición especial como serie aparte:** «El mapa de los días rotos #5 Edición Especial» repite el tomo 5 de su serie y lleva el número dentro del título. Cuenta dos veces.
- **Tomos únicos:** de las 4 filas sin número, tres son tomos únicos y una es la edición especial anterior. La pantalla las muestra como «1 tomo» y no distingo un tomo único de una edición especial sin número, así que no lo afirmo.
- **Cambio de editorial:** si una serie cambia de editorial, hoy se parte en dos. El modelo lo permite y el conjunto no lo ejercita.
- **Títulos con «¡» o «¿»:** se ordenan al final porque la base de datos compara letra a letra. Es cosmético y está pendiente.
- **Una coma dentro del título:** «Un invierno largo, muy largo» va entre comillas dobles, para probar el separador del cargador.

## La ficha de Biblioteca y sus límites

El dominio de la Biblioteca (`Comicteca.Domain`) ya modela el catálogo canónico que describe qué publicaciones existen, separado de la colección personal que dice cuáles tengo. La etapa 1 de los [ADR 0015](adr/0015-isbn-ean-alta-asistida.md) y [ADR 0018](adr/0018-biblioteca-fuente-de-verdad.md) tiene el modelo de dominio probado y el mapeo EF con su migración aplicada y verificada solo en SQLite. El script de SQL Server del mismo modelo está generado y comprobado en pruebas; esas migraciones todavía no se han aplicado en Azure SQL y quedan pendientes de despliegue. Las migraciones crean `ColeccionesBiblioteca`, `ObrasBiblioteca`, `FichasBiblioteca` y `Cuarentena`, y en `Tomos` añaden `FichaBibliotecaId` y `Codigo`; en `Cuarentena` añaden `Codigo` nullable para conservar el EAN/ISBN de la fila. `FichaBibliotecaId` es nullable en persistencia para conservar filas heredadas, aunque el dominio y las altas nuevas la exigen; `Numero` y `Edicion` se renombran a `NumeroHeredado` y `EdicionHeredada` sin borrar filas. `Tomo` deriva el número y la edición de su ficha en las filas nuevas; el lector solo usa los campos heredados cuando no hay ficha y no existe copia editable de título, editorial, número, edición ni código en la colección. El alta de un tomo por API solo acepta `fichaBibliotecaId`: cualquier otro campo —por ejemplo `id`, `numero`, `edicion`, `titulo`, `editorial` o `codigoEan`— se rechaza con 400 en `errors.campos`; la ficha ausente o vacía devuelve 400 en `errors.fichaBibliotecaId`; una serie o ficha inexistente devuelve 404; una ficha ya vinculada a otro tomo o un EAN derivado ya vinculado devuelve 409 con un mensaje claro. No crea ni modifica fichas de la Biblioteca. La lectura expone en `TomoDto` los campos de catálogo de solo lectura `FichaBibliotecaId`, `Titulo`, `Editorial` y `CodigoEan` derivados de la ficha; las filas heredadas sin ficha solo muestran su número y edición heredados y su código. La baja de un tomo solo quita la posesión de la colección y conserva la ficha; borrar una serie tampoco borra sus fichas. La web y Android ya no ofrecen alta libre de tomos y muestran el aviso de que el alta se hará desde la Biblioteca; el alta desde esa pantalla en web y Android sigue pendiente. La siembra de demostración crea las fichas que enlaza. La lectura de la Biblioteca se expone con el puerto `IBibliotecaReader` en `Comicteca.Application` y el adaptador `EfBibliotecaReader` en `Comicteca.Infrastructure`, que lee con `AsNoTracking` y sin servicios externos. `GET /api/biblioteca/fichas/{id}` devuelve la ficha o 404. `GET /api/biblioteca/fichas` busca por `codigo` —EAN/ISBN normalizado con la misma `Validacion.NormalizarCodigo` del contrato compartido, con 400 y el motivo en `errors.codigo` si no es válido y 404 solo si el EAN válido no existe en la Biblioteca; si el EAN existe pero los demás filtros combinados no dejan resultados, la respuesta es 200 con página vacía—, `titulo`, `coleccion` o `editorial` (contiene, sin distinguir mayúsculas) y `numero` (positivo, 400 si no lo es); la paginación se normaliza y ajusta como el listado (24 por defecto, máximo 100, página mínima 1). `ConsultaDeBiblioteca.Crear` valida que el código sea un EAN-13 normalizado y que el número sea positivo. Los DTOs `FichaBibliotecaDto` y `PaginaDeFichasBibliotecaDto` son de solo lectura: no exponen entidades, no tienen setters mutables ni campos de posesión de la colección personal. Todas las rutas exigen la misma autenticación que el resto de la API y no existe escritura de la Biblioteca en la API en este paso. Faltan las pantallas de consulta en web y Android, el alta desde la Biblioteca en web y Android y exponer en API y pantallas el mantenimiento de la Biblioteca; el caso de uso de importación (`IMantenimientoBiblioteca`, `EfMantenimientoBiblioteca`, `ValidadorImportacionBiblioteca` y `LectorCsvBiblioteca`) está implementado y probado en local con SQLite temporal, sin ruta HTTP ni pantalla. `Serie` y `Tomo` siguen siendo el modelo de la colección.

La conciliación de la colección con la Biblioteca está en estado **Parcial** y se ejecuta con `POST /api/conciliacion`: acepta el CSV —con la misma cabecera y la quinta columna opcional `Codigo` (o sus alias `CodigoEan` e `Isbn`) para el EAN/ISBN— o un objeto JSON con `csv` —sin distinguir mayúsculas, sin claves repetidas y sin campos extra—, y también un cuerpo vacío para reconciliar solo las filas heredadas de la base. El límite general de 16 KB por cuerpo se eleva a 1 MB solo en `POST /api/conciliacion` para que quepa el CSV completo. Cada fila se resuelve primero por EAN/ISBN normalizado y, si no hay coincidencia, por título, editorial y número; solo una coincidencia única confirma. Las filas confirmadas quedan enlazadas a su ficha de Biblioteca —las heredadas en el mismo `Tomo` y las del CSV en un `Tomo` nuevo dentro de su `Serie`—; las que no se resuelven o son ambiguas se conservan en `Cuarentena` con el código EAN/ISBN cuando la fila lo trae y la marca «sin conciliar» —retirándolas de `Tomos` si eran heredadas, sin perder sus datos y eliminando las series que quedan vacías—. La cuarentena se deduplica por serie, editorial, número, edición y código, no crea ni modifica fichas de Biblioteca y no cuenta como colección ni como Biblioteca; cuando una fila se resuelve más tarde, su entrada obsoleta se retira de `Cuarentena` sin tocar las no resueltas. Repetir la conciliación no duplica enlaces ni filas de cuarentena. `GET /api/cuarentena` devuelve esas filas, incluido `Codigo`, en solo lectura. La consulta de la cuarentena está disponible en web (validada en local con la e2e el 22 de diciembre de 2026) y en Android (parcial: cliente y ViewModel probados con 142 pruebas del núcleo y la pantalla recorrida con sesión en la e2e del emulador el 22 de diciembre de 2026 contra el emisor de prueba; faltan el login con la cuenta real y la prueba en un móvil físico); faltan la interfaz para lanzar la conciliación, aplicar las migraciones en Azure SQL y ejecutar la conciliación sobre la colección real; las pruebas usan SQLite temporal y el conjunto de demostración.

La jerarquía tiene tres niveles:

| Nivel | Tipo | Campos obligatorios | Campos opcionales |
|---|---|---|---|
| Colección | `ColeccionBiblioteca` | Identificador y nombre (hasta 200 caracteres) | — |
| Obra | `ObraBiblioteca` | Identificador, colección existente y título (hasta 200 caracteres) | — |
| Edición o ficha | `FichaBiblioteca` | Identificador, obra existente y editorial (hasta 120 caracteres) | Número positivo, edición o formato (hasta 200 caracteres) y `CodigoEan` |

`CodigoEan` es un objeto de valor opcional en la ficha: solo admite trece dígitos y un dígito de control EAN-13 válido, y se guarda ya normalizado. `Comicteca.Client.Validacion.NormalizarCodigo` convierte lo que se teclea o escanea —quita espacios y guiones, acepta EAN-13, ISBN-10 con `x` minúscula y UPC-A y exige que el EAN-13 resultante tenga dígito de control válido—; el dominio no la duplica y rechaza cualquier texto que no sea ya un EAN-13 válido, y las pruebas de paridad comprueban que ambos aceptan y rechazan los mismos códigos. La API referencia `Comicteca.Client` solo para esa normalización y validación; el paquete de resiliencia del cliente es privado y el grafo compilado de la API no incluye dependencias de red. La búsqueda exacta `GET /api/tomos/por-codigo/{codigo}` está autenticada como el resto de la API, responde 400 con el motivo si el código no es válido, 404 si el EAN válido no está en la colección y 200 con el tomo y su serie en DTOs de solo lectura, sin consultar servicios externos. El [ADR 0015](adr/0015-isbn-ean-alta-asistida.md) sigue siendo la referencia de esta etapa.

Las invariantes de la Biblioteca son:

- La colección, la obra y la ficha exigen sus campos obligatorios, respetan las longitudes máximas y rechazan identificadores vacíos. Los constructores públicos validan los campos propios de cada entidad; es el agregado `Biblioteca` el que exige que las referencias apunten a una colección u obra que ya existen en él.
- Una ficha puede no tener código EAN; varias fichas sin código no chocan entre sí. Cuando el código existe, no se repite en dos fichas.
- No se repiten identificadores ni dos fichas con la misma obra, editorial, número y edición o formato. El dominio compara editorial y edición con `OrdinalIgnoreCase`; en base de datos el índice único usa columnas normalizadas (`EditorialNormalizada`, `NumeroNormalizado` y `EdicionNormalizada`) para tratar mayúsculas y minúsculas como iguales y comparar nulos de número y edición como el mismo valor vacío.
- Un `Tomo` exige una ficha existente en el dominio y en las altas nuevas; la referencia a la ficha es única en la colección y su número y edición se derivan de la ficha, sin setters públicos de catálogo; su `Codigo` es nulo o un EAN-13 único cuando existe, derivado de la ficha en las altas nuevas y con 409 si ya está vinculado a otro tomo. En persistencia `FichaBibliotecaId` es nullable solo para conservar filas heredadas, con un índice único filtrado a los valores presentes que admite varias filas nulas hasta la conciliación.
- Las filas heredadas sin ficha no se borran ni se mueven en bloque al migrar: permanecen en `Tomos` con `NumeroHeredado` y `EdicionHeredada` hasta la conciliación. La migración crea `Cuarentena` vacía, separada de `Serie` y `Tomo`, con una columna `Codigo` opcional para conservar el EAN/ISBN de la fila cuando lo trae; la conciliación mueve allí las filas no resueltas y la aplicación solo la expone en lectura, marcada «sin conciliar».
- La Biblioteca no guarda posesión ni campos de la colección personal: no referencia `Serie` ni `Tomo`, ni copia lo que tengo en la estantería. Qué fichas tengo se decidirá en el modelo de la colección.

El modelo deja abiertas las decisiones que corresponden al propietario y no parte una obra ni una colección por ellas:

- **Edición especial:** puede ser otra ficha de la misma obra con el mismo número y una edición o formato distinto, sin crear una obra nueva.
- **Tomo único:** se representa con una ficha sin número, y también sin edición o formato si no se conoce.
- **Cambio de editorial:** la editorial vive en cada ficha, así que una obra de la misma colección puede tener fichas de editoriales distintas sin partirse.

El género y las portadas siguen fuera del modelo. Este paso tampoco cierra cómo se agruparán esas fichas en la interfaz ni el procedimiento de mantenimiento, que serán los siguientes cambios.

## Lecturas sin seguimiento y escrituras con seguimiento

`AsNoTracking()` evita llenar el `ChangeTracker` en las lecturas que solo alimentan DTO, pero la entidad resultante no sigue los cambios: si se modifica y se guarda, el `SaveChangesAsync` puede devolver 0 sin actualizar nada. Por eso las lecturas puras —listados, detalle, auditoría y comprobaciones de existencia— van sin seguimiento, y las cargas que se modifican o borran lo conservan. La regla y sus consecuencias están en el [ADR 0014](adr/0014-consultas-sin-seguimiento.md).

## Reglas que me pongo

1. Toda cifra lleva fecha y fuente. Sin fecha, no la publico.
2. Separo lo que he medido de lo que supongo: «hay 65 filas» no es «tengo 65 cómics».
3. El CSV versionado es inventado. La colección real no está en la copia actual ni en el historial alcanzable: se carga en local y, desde el 2026-11-28, en la instancia de Azure; no se versiona.
4. Un hueco no es un error de la editorial ni una falta confirmada: es la diferencia entre lo que tengo y lo que conozco.

## Cómo lo actualizo

El conjunto de demostración se edita a mano y se vuelve a cargar borrando la base local. La colección real se carga apuntando `Datos__RutaCsv` a un archivo de fuera del repositorio, con la base vacía (borra la base local o usa una nueva):

```bash
Datos__RutaCsv=/ruta/a/mi-coleccion.csv dotnet run --project src/Comicteca.Api
```

En la instancia de Azure se cargó el 2026-11-28 por la API, con la sesión del propietario, no por SQL. El repositorio y el CI siguen usando el conjunto inventado; no hay analítica ni terceros, y el pie declara que es una aplicación personal.

La actualización automática es la fase de novedades y está en [`plan.md`](plan.md).
