# Los datos: de dónde salen y qué puedo afirmar

`data/coleccion.csv` es un conjunto inventado: veinte series que no existen, con la misma forma que una exportación de mi colección. Está en el repositorio como conjunto de demostración, para enseñar la aplicación con datos que no son míos. La colección real no está en la copia actual ni en el historial alcanzable —se reescribió para retirarla—: se guarda fuera de Git, se monta en el contenedor con `COMICTECA_CSV` y se carga en la base local. Sus cifras y nombres no se publican. La idea es la misma que con la colección de verdad: una lista de la compra no dice lo que hay en la nevera, y un CSV no dice lo que hay en la estantería hasta que lo compruebo.

## Qué guarda el archivo

La siembra de la colección usa un CSV con cabecera `Serie,Editorial,Numero,Edicion` y una quinta columna opcional `Leido` (`si`, `true` o `1`; si falta, queda sin leer). El conjunto de demostración no trae la quinta columna. Respeta comillas y comas en el título.

| Campo | Para qué sirve |
|---|---|
| Serie | Agrupa los tomos y da el título de la obra |
| Editorial | Filtra y ordena |
| Número | Ordena y permite ver huecos |
| Edición | Formato de la edición; solo informa |
| Leído | Estado inicial de la cuenta local; opcional |

La importación de fichas del Catálogo por la API usa otro CSV con cabecera fija `Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan`, admite vacíos en los campos opcionales y es atómica: si una fila falla, no escribe ninguna. No es el CSV de la colección: uno mantiene el Catálogo y el otro se usa para sembrar o conciliar la colección heredada.

## Qué no guarda, y por qué

- **Identificadores y direcciones de fuentes externas:** la aplicación no consulta catálogos de terceros ni guarda URL de origen, selectores o credenciales. El Catálogo es propio.
- **Fechas de compra y de lectura:** no las uso, así que no las guardo.
- **Idioma:** todos los tomos están en español; una columna que siempre dice lo mismo no informa.
- **Portadas y precios:** las imágenes no son mías y el precio cambia.

## Lo que hay en el archivo de demostración

Cifras contadas sobre `data/coleccion.csv`.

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

## El modelo de Catálogo y cuenta

El [ADR 0020](adr/0020-catalogo-canonico-y-estados-de-cuenta.md) fija el modelo vigente: el **Catálogo** local guarda colecciones, obras y fichas bibliográficas (`ColeccionesBiblioteca`, `ObrasBiblioteca`, `FichasBiblioteca`), y la posesión y la lectura viven en `AsociacionCuenta` (`CuentaId`, `FichaBibliotecaId`, `Tengo`, `Leido`), únicos por cuenta y ficha. `Tengo` y `Leido` son independientes: se admite «Leído» sin «Tengo» y `false/false` borra la asociación sin tocar la ficha ni el Catálogo. La cuenta local fija es `propietario`; no crea fichas ni series.

- La siembra inicial crea las fichas a partir del CSV y asocia todas a `propietario` con `Tengo = true` y `Leido` según la quinta columna. Si la base ya tiene fichas o filas heredadas, no vuelve a sembrar.
- La administración del Catálogo se expone en `/api/biblioteca/fichas` con consulta paginada, alta, edición, baja con confirmación e importación; la baja devuelve 409 solo si un `Tomo` heredado la referencia.
- La conciliación de una colección heredada (`POST /api/conciliacion`) enlaza filas por EAN/ISBN o por título, editorial y número, y manda las no resueltas a `Cuarentena` en solo lectura. Repetirla no duplica enlaces ni filas. No crea ni modifica fichas del Catálogo.
- Las tablas heredadas `Series` y `Tomos` se conservan temporalmente para migración y conciliación; la API actual no las expone en rutas propias. La retirada física queda pendiente hasta que no hagan falta.
- El género y las portadas siguen fuera del modelo. El filtrado de «Mi colección» es por editorial y texto; la búsqueda por EAN/ISBN normaliza espacios, guiones, ISBN-10 y UPC-A y valida el dígito de control.

## Reglas que me pongo

1. Lo que no necesito no lo guardo.
2. Si un dato es personal, no se publica; la colección real solo vive en el equipo y su copia local.
3. El CSV versionado es inventado. La colección real no está en la copia actual ni en el historial alcanzable: se carga con `Datos__RutaCsv` o `COMICTECA_CSV` en el contenedor local; no se versiona.
4. La documentación y los scripts no llevan rutas personales, nombres reales ni recuentos de la colección real.
5. Cualquier cambio de formato del CSV se prueba con el conjunto de demostración y con fixtures sintéticos antes de tocar la colección real.

## Cómo lo actualizo

La base local se siembra una sola vez al arrancar sobre un volumen vacío. Para importar una colección corregida en local se prepara el CSV fuera de Git, se detiene la pila, se conserva una copia con `scripts/comicteca-copia`, se recrea el volumen (`docker compose down -v`) y se vuelve a arrancar con el CSV montado. Antes de adoptar datos nuevos se prueba una restauración con `scripts/comicteca-probar-restauracion`. El repositorio y el CI siguen usando el conjunto inventado; no hay secretos ni CSV reales en el árbol.
