# Los datos: de dónde salen y qué puedo afirmar

`data/coleccion.csv` es un conjunto inventado: veinte series que no existen, con la misma forma que una exportación de mi colección. Está en el repositorio como conjunto de demostración, para enseñar la aplicación con datos que no son míos. La colección real, exportada el 3 de noviembre de 2026, no está en la copia actual ni en el historial alcanzable —se reescribió para retirarla—: se carga con `Datos__RutaCsv` y, desde el 2026-11-28, está en la instancia de Azure. Sus cifras no se publican. La idea es la misma que con la colección de verdad: una lista de la compra no dice lo que hay en la nevera, y un CSV no dice lo que hay en la estantería hasta que lo compruebo.

## Qué guarda el archivo

Tiene cuatro columnas: serie, editorial, número y edición. La conciliación admite además una quinta columna opcional `Codigo` con el EAN/ISBN de la fila; el conjunto de demostración no la incluye.

La importación de fichas de Catálogo usa un CSV propio con cabecera fija `Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan`, respeta comillas y comas en el título y admite vacíos en los campos opcionales. No es el CSV de la colección: uno mantiene el Catálogo y el otro se concilia contra él; ninguno crea fichas desde el alta de la colección.

| Campo | Para qué sirve |
|---|---|
| Serie | Agrupa los tomos y da el título |
| Editorial | Filtra y ordena |
| Número | Ordena y permite ver huecos |
| Edición | Formato de la edición; solo informa |

## Qué no guarda, y por qué

- **Identificadores y direcciones de la web de origen en el CSV versionado:** no me sirven y no quiero redistribuirlos. La caché del ADR 0020 guarda en tiempo de ejecución la procedencia y la URL de origen en mapeos y ejecuciones, fuera del repositorio y sin exponer URL ni token en las respuestas de la API.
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

El dominio de la Biblioteca (`Comicteca.Domain`) modela el Catálogo local como proyección de lo publicado, separado de los estados de cada cuenta. El [ADR 0020](adr/0020-catalogo-canonico-y-estados-de-cuenta.md) consolida el modelo: ese plano se llama **Catálogo** en el producto, las fuentes externas son la referencia editorial y la posesión ya no vive en `Tomo`, sino en `AsociacionCuenta`, con `Tengo` y `Leido` independientes, únicos por cuenta y ficha, compartiendo `CuentaId` desde el primer lote aunque la autorización siga limitada a una sola cuenta. La etapa 1 del ADR 0020 tiene el modelo de dominio probado y el mapeo EF con sus migraciones aplicadas y verificadas en SQLite y en Azure SQL el 27 de diciembre de 2026, junto con la recuperación de la colección real. Las migraciones crean `ColeccionesBiblioteca`, `ObrasBiblioteca`, `FichasBiblioteca`, `Cuarentena` y `AsociacionesCuenta`, y en `Tomos` añaden `FichaBibliotecaId` y `Codigo`; en `Cuarentena` añaden `Codigo` nullable para conservar el EAN/ISBN de la fila. `FichaBibliotecaId` es nullable en persistencia para conservar filas heredadas, aunque el dominio y las altas nuevas la exigen; `Numero` y `Edicion` se renombran a `NumeroHeredado` y `EdicionHeredada` sin borrar filas. La migración de `AsociacionesCuenta` crea la tabla e inserta una asociación con `Tengo = true` y `Leido = false` por cada `FichaBibliotecaId` distinto de `Tomos` bajo el marcador `cuenta-migrada`, sin inventar lecturas; al arrancar, la API reclama esas filas a la cuenta permitida en una transacción y descarta el duplicado si la cuenta destino ya tenía la ficha. La siembra de demostración crea las fichas del Catálogo que enlaza y asocia todas las fichas a la cuenta permitida con `Tengo = true` y `Leido = false`, sin crear `Serie` ni `Tomo`. `Serie` y `Tomo` se conservan temporalmente en el esquema para la migración y la conciliación, pero la API actual no los expone en rutas propias ni los escribe; solo la conciliación los usa y escribe como puente transitorio. Las rutas antiguas `GET/POST /api/series`, `GET /api/series/{id}`, `POST/DELETE /api/series/{id}/tomos`, `DELETE /api/series/{id}`, `GET /api/tomos/por-codigo/{codigo}` y `POST /api/biblioteca/fichas/{id}/coleccion` están retiradas y responden 404 con sesión. La web y Android ya no ofrecen alta libre de series ni tomos ni «Lo tengo»; la cuenta solo marca estados sobre fichas existentes del Catálogo. La lectura del Catálogo se expone con `IBibliotecaReader` en `Comicteca.Application` y `EfBibliotecaReader` en `Comicteca.Infrastructure`, que lee con `AsNoTracking` y sin servicios externos. `GET /api/biblioteca/fichas/{id}` devuelve la ficha o 404. `GET /api/biblioteca/fichas` busca por `codigo` —EAN/ISBN normalizado con la misma `Validacion.NormalizarCodigo` del contrato compartido, con 400 y el motivo en `errors.codigo` si no es válido y 404 solo si el EAN válido no existe en el Catálogo; si el EAN existe pero los demás filtros combinados no dejan resultados, la respuesta es 200 con página vacía—, `titulo`, `coleccion` o `editorial` (contiene, sin distinguir mayúsculas) y `numero` (positivo, 400 si no lo es); la paginación se normaliza y ajusta como el listado (24 por defecto, máximo 100, página mínima 1). `ConsultaDeBiblioteca.Crear` valida que el código sea un EAN-13 normalizado y que el número sea positivo. Los DTOs `FichaBibliotecaDto` y `PaginaDeFichasBibliotecaDto` son de solo lectura: no exponen entidades, no tienen setters mutables ni campos de posesión de la colección personal.

El mantenimiento del Catálogo se expone en `POST /api/biblioteca/fichas`, `PUT /api/biblioteca/fichas/{id}`, `DELETE /api/biblioteca/fichas/{id}` y `POST /api/biblioteca/importacion` (`IMantenimientoBiblioteca`, `EfMantenimientoBiblioteca`, `ValidadorImportacionBiblioteca` y `LectorCsvBiblioteca`), separado de los estados de cuenta. La importación admite CSV o JSON de hasta 1 MB y es atómica: o entra entera con sus recuentos o no escribe nada; si se rechaza responde 400 `ValidationProblem` con los errores agrupados por campo camelCase y textos `Fila N: motivo`, nunca 409, y los conflictos 409 quedan en alta, edición y baja de fichas. Crear o corregir una ficha crea la colección o la obra si no existen, normaliza el EAN con el contrato compartido y actualiza en la misma transacción el código derivado de los tomos heredados enlazados; un choque de EAN o de clave natural devuelve 409. La baja borra las asociaciones de cuenta de la ficha para no impedir la administración del Catálogo y se bloquea con 409 si algún tomo heredado referencia la ficha; no borra en cascada. La web y Android tienen pantalla de Catálogo con consulta, ficha, formularios de alta, edición y baja, importación CSV y búsqueda por código, sin «Lo tengo» ni alta en la colección; la web permite pegar el CSV o cargar un archivo de hasta 1 MB y limpia filtros y banners de código antes de recargar cuando el lote entra, mientras que Android pega texto CSV —no usa selector de archivo del sistema— y recarga sin filtros de código ni número; ambas muestran los errores 400 por fila, campo y motivo y conservan compatibilidad defensiva con la forma antigua `200 Importada=false` que la API actual nunca emite. El lector con cámara solo busca y confirma, nunca crea, y cae a entrada manual si no hay permiso o cámara: en web usa `BarcodeDetector` con respaldo `@zxing/library` 0.21.3 (Apache-2.0) empaquetado sin CDN y en Android `ZXing.Net.Maui.Controls` 0.10.4 (MIT) con permiso `CAMERA` pedido al pulsar y formatos EAN-13, EAN-8, UPC-A y UPC-E. La suite local quedó en verde el 27 de diciembre de 2026 con 458 pruebas .NET (387 de la API y el dominio y 71 del contrato compartido) y 245 del núcleo Android; las 184 comprobaciones e2e web se repitieron en verde el 27 de diciembre de 2026 tras añadir la UI de fuentes y conflictos y las 25 comprobaciones de privacidad se ejecutaron en verde el 27 de diciembre de 2026; las migraciones y la recuperación de la colección real se verificaron en Azure SQL el 27 de diciembre de 2026 con una restauración previa comprobada y sin pérdida de datos; la e2e Android se ejecutó en el emulador API 35 con 84 comprobaciones en verde el 27 de diciembre de 2026 sobre el APK compilado; siguen pendientes la prueba en navegador y móvil reales, la cámara real, conciliar la colección real y probar fuentes reales configuradas fuera del repositorio.
La conciliación de la colección con el Catálogo está en estado **Parcial** y se ejecuta con `POST /api/conciliacion`: acepta el CSV —con la misma cabecera y la quinta columna opcional `Codigo` (o sus alias `CodigoEan` e `Isbn`) para el EAN/ISBN— o un objeto JSON con `csv` —sin distinguir mayúsculas, sin claves repetidas y sin campos extra—, y también un cuerpo vacío para reconciliar solo las filas heredadas de la base. El límite general de 16 KB por cuerpo se eleva a 1 MB solo en `POST /api/conciliacion` y en `POST /api/biblioteca/importacion` para que quepan los CSV completos. Cada fila se resuelve primero por EAN/ISBN normalizado y, si no hay coincidencia, por título, editorial y número; solo una coincidencia única confirma. Las filas confirmadas quedan enlazadas a su ficha de Catálogo —las heredadas en el mismo `Tomo` y las del CSV en un `Tomo` nuevo dentro de su `Serie` como puente transitorio— y además crean o actualizan la `AsociacionCuenta` de la cuenta de la petición con `Tengo = true`, conservando el `Leido` existente sin inventar lecturas. Las que no se resuelven o son ambiguas se conservan en `Cuarentena` con el código EAN/ISBN cuando la fila lo trae y la marca «sin conciliar» —retirándolas de `Tomos` si eran heredadas, sin perder sus datos y eliminando las series que quedan vacías—. La cuarentena se deduplica por serie, editorial, número, edición y código, no crea ni modifica fichas de Catálogo y no cuenta como colección ni como Catálogo; cuando una fila se resuelve más tarde, su entrada obsoleta se retira de `Cuarentena` sin tocar las no resueltas. Repetir la conciliación no duplica enlaces, asociaciones ni filas de cuarentena. `GET /api/cuarentena` devuelve esas filas, incluido `Codigo`, en solo lectura. La consulta de la cuarentena está disponible en web (validada en local con la e2e el 22 de diciembre de 2026) y en Android (parcial: cliente y ViewModel probados en el núcleo el 26 de diciembre de 2026 y la pantalla recorrida con sesión en la e2e del emulador el 22 de diciembre de 2026 contra el emisor de prueba; faltan el login con la cuenta real, la prueba en un móvil físico y repetir la e2e Android con las pantallas nuevas); las migraciones y la recuperación de la colección real se verificaron en Azure SQL el 27 de diciembre de 2026; faltan la interfaz para lanzar la conciliación y ejecutar la conciliación sobre la colección real; las pruebas usan SQLite temporal y el conjunto de demostración.

La jerarquía del Catálogo tiene tres niveles:

| Nivel | Tipo | Campos obligatorios | Campos opcionales |
|---|---|---|---|
| Colección | `ColeccionBiblioteca` | Identificador y nombre (hasta 200 caracteres) | — |
| Obra | `ObraBiblioteca` | Identificador, colección existente y título (hasta 200 caracteres) | — |
| Edición o ficha | `FichaBiblioteca` | Identificador, obra existente y editorial (hasta 120 caracteres) | Número positivo, edición o formato (hasta 200 caracteres) y `CodigoEan` |

`CodigoEan` es un objeto de valor opcional en la ficha: solo admite trece dígitos y un dígito de control EAN-13 válido, y se guarda ya normalizado. `Comicteca.Client.Validacion.NormalizarCodigo` convierte lo que se teclea o escanea —quita espacios y guiones, acepta EAN-13, ISBN-10 con `x` minúscula y UPC-A y exige que el EAN-13 resultante tenga dígito de control válido—; el dominio no la duplica y rechaza cualquier texto que no sea ya un EAN-13 válido, y las pruebas de paridad comprueban que ambos aceptan y rechazan los mismos códigos. La API referencia `Comicteca.Client` solo para esa normalización y validación; el paquete de resiliencia del cliente es privado y el grafo compilado de la API no incluye dependencias de red. La búsqueda exacta `GET /api/catalogo/por-codigo/{codigo}` está autenticada como el resto de la API, normaliza y valida el código, responde 400 con el motivo en `errors.codigo` si no es válido, 404 si el EAN válido no está en el Catálogo y 200 con `FichaConEstadoDto` —la ficha de solo lectura y los estados `Tengo` y `Leido` actuales de la cuenta—, sin consultar servicios externos. `GET /api/mi-coleccion` pagina y filtra por texto y editorial los grupos por obra y editorial de la cuenta con `Tengo`, `Leido` y `Total` del Catálogo, y `GET /api/mi-coleccion/{obraId}?editorial=` devuelve todas las fichas de esa obra y editorial con sus estados; `PUT /api/cuenta/fichas/{id}/estado` recibe `{tengo, leido}` obligatorios, rechaza campos extra, permite las cuatro combinaciones incluidas `leido` sin `tengo`, borra la asociación cuando ambos son falsos y responde 200 con el estado resultante. El [ADR 0020](adr/0020-catalogo-canonico-y-estados-de-cuenta.md) es la referencia del modelo de asociaciones y de esta etapa.

Las invariantes de la Biblioteca son:

- La colección, la obra y la ficha exigen sus campos obligatorios, respetan las longitudes máximas y rechazan identificadores vacíos. Los constructores públicos validan los campos propios de cada entidad; es el agregado `Biblioteca` el que exige que las referencias apunten a una colección u obra que ya existen en él.
- Una ficha puede no tener código EAN; varias fichas sin código no chocan entre sí. Cuando el código existe, no se repite en dos fichas.
- No se repiten identificadores ni dos fichas con la misma obra, editorial, número y edición o formato. El dominio compara editorial y edición con `OrdinalIgnoreCase`; en base de datos el índice único usa columnas normalizadas (`EditorialNormalizada`, `NumeroNormalizado` y `EdicionNormalizada`) para tratar mayúsculas y minúsculas como iguales y comparar nulos de número y edición como el mismo valor vacío.
- Un `Tomo` heredado exige una ficha existente en el dominio y en la conciliación; en persistencia `FichaBibliotecaId` es nullable solo para conservar filas heredadas, con un índice único filtrado a los valores presentes que admite varias filas nulas hasta la conciliación. La API actual no expone altas ni bajas de `Tomo` ni de `Serie`. La asociación de cuenta exige cuenta y ficha existentes, es única por `(CuentaId, FichaBibliotecaId)`, rechaza `false/false` en su constructor y en `Actualizar` —porque desmarcar los dos elimina la fila— y su borrado de ficha está restringido por FK.
- Las filas heredadas sin ficha no se borran ni se mueven en bloque al migrar: permanecen en `Tomos` con `NumeroHeredado` y `EdicionHeredada` hasta la conciliación. La migración crea `Cuarentena` vacía, separada de `Serie` y `Tomo`, con una columna `Codigo` opcional para conservar el EAN/ISBN de la fila cuando lo trae; la conciliación mueve allí las filas no resueltas y la aplicación solo la expone en lectura, marcada «sin conciliar». La migración de asociaciones convierte cada `Tomo` con ficha en una asociación `Tengo = true` y `Leido = false` y conserva la cuarentena y las filas no conciliadas.
- El Catálogo no guarda posesión ni estados de cuenta: no referencia `Serie` ni `Tomo`, ni copia lo que tengo o he leído. Los estados viven en `AsociacionCuenta`; la cuenta solo asocia fichas existentes del Catálogo, sin alta libre de fichas, series ni tomos, y la baja de una asociación no toca el Catálogo. «Mi colección» se deriva del Catálogo agrupando las asociaciones por obra y editorial.

El modelo deja abiertas las decisiones que corresponden al propietario y no parte una obra ni una colección por ellas:

- **Edición especial:** puede ser otra ficha de la misma obra con el mismo número y una edición o formato distinto, sin crear una obra nueva.
- **Tomo único:** se representa con una ficha sin número, y también sin edición o formato si no se conoce.
- **Cambio de editorial:** la editorial vive en cada ficha, así que una obra de la misma colección puede tener fichas de editoriales distintas sin partirse.

El género y las portadas siguen fuera del modelo. El lote del 25 de diciembre añadió las pantallas de Catálogo y su procedimiento de mantenimiento por API, con consulta, alta, edición, baja con confirmación e importación CSV atómica. El lote del 26 de diciembre implementó el modelo completo del ADR 0020 —`AsociacionCuenta`, «Mi colección», detalle de obra, estados `Tengo`/`Leido` independientes, retirada de las rutas de series, tomos y «Lo tengo», migraciones de backfill y el modelo de procedencia externa con adaptadores genéricos, sincronización transaccional, conflictos, mapeos, correcciones locales y las siete rutas `/api/fuentes` y `/api/biblioteca/fichas/{id}/procedencia`, con contrato y UI equivalente en web y Android— y sigue **Parcial** tras la validación local del 27 de diciembre de 2026 con SQLite, datos de demostración y descargador falso en memoria —458 pruebas .NET, 245 del núcleo Android, 184 comprobaciones e2e web el 27 de diciembre de 2026 y 25 comprobaciones de privacidad el 27 de diciembre de 2026— y la verificación en Azure SQL el 27 de diciembre de 2026 de las migraciones y la recuperación de la colección real con restauración previa comprobada, por la prueba en navegador y móvil reales y la cámara real (el APK del modelo nuevo se compiló y la e2e Android pasó 84 comprobaciones en el emulador API 35 el 27 de diciembre de 2026), la validación de cabeceras en contenedor, la conciliación de la colección real, la prueba con fuentes reales configuradas fuera del repositorio y la implementación de la interfaz para lanzar la conciliación desde pantalla.

## Lecturas sin seguimiento y escrituras con seguimiento

`AsNoTracking()` evita llenar el `ChangeTracker` en las lecturas que solo alimentan DTO, pero la entidad resultante no sigue los cambios: si se modifica y se guarda, el `SaveChangesAsync` puede devolver 0 sin actualizar nada. Por eso las lecturas puras —listados, detalle, auditoría y comprobaciones de existencia— van sin seguimiento, y las cargas que se modifican o borran lo conservan. La regla y sus consecuencias están en el [ADR 0014](adr/0014-consultas-sin-seguimiento.md).

## Fuentes externas, secretos y anonimato

El Catálogo local es una caché o proyección de fuentes externas según el [ADR 0020](adr/0020-catalogo-canonico-y-estados-de-cuenta.md). Las fuentes concretas, sus nombres, URL, selectores, identificadores y credenciales no se versionan: viven en configuración local ignorada por Git (`FuentesExternas:Fuentes` en `appsettings.Local.json`), variables de entorno (`FuentesExternas__Fuentes__...`) o secretos del despliegue. En el repositorio público solo se usan alias, adaptadores genéricos por formato (`api-json`, `feed-json`, `sitemap-producto`, `calendario-html`), datos de demostración y fixtures sintéticos. La caché guarda los metadatos bibliográficos necesarios y su procedencia en `FuentesCatalogo`, `MapeosExternos`, `CorreccionesLocales`, `EjecucionesSincronizacion` y `ConflictosSincronizacion`; no copia HTML completo, sinopsis extensas, portadas ni la colección real. La API no devuelve la URL de configuración de la fuente, su token ni sus selectores; las respuestas de procedencia y conflictos incluyen `UrlOrigen`, el enlace del ítem en la fuente, y `GET /api/fuentes` solo alias, formato, estado y recuentos. Los campos configurables son alias, formato, URL, activa, editorial y colección por defecto, token opcional, ritmo, tamaño máximo, ruta de elementos, patrón, patrón de URL, número máximo de elementos y mapeo de campos.

Regla práctica: si un dato puede causar un problema legal, de términos de uso, de seguridad o de privacidad, se anonimiza con un alias o se queda en el PC o en un secreto. Nunca se escribe en el repositorio, una rama, un commit, una pull request o la documentación pública. La colección real tampoco sale de la instancia de Azure ni del equipo.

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

En la instancia de Azure se cargó el 2026-11-28 por la API, con la sesión del propietario, no por SQL. El repositorio y el CI siguen usando el conjunto inventado; la API desplegada todavía no consulta fuentes externas reales configuradas fuera del repositorio ni el CI tiene secretos de fuentes, y el pie declara que es una aplicación personal.

La actualización automática es la fase de novedades y está en [`plan.md`](plan.md).
