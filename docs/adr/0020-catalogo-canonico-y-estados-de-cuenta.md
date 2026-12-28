# 0020 — Catálogo propio, identificación por EAN/ISBN y estados de cuenta

**Fecha:** 26 de diciembre de 2026 (revisado el 27 de diciembre de 2026 tras la migración local)
**Estado:** Aceptada

> **Documento único.** Este ADR consolida y sustituye a los ADR 0015, 0018, 0019 y 0021. Recoge la identificación por EAN/ISBN y el lector, la separación entre Catálogo y Cuenta, el mantenimiento y la conciliación. Las fuentes externas y la procedencia externa se retiraron en la [migración a Docker local](0022-migracion-a-docker-local.md): el Catálogo es propio. El estado de validación y lo pendiente están en la sección final y en [`AGENTS.md`](../../AGENTS.md) §Estados.

## De qué iba

Comicteca nació mezclando dos cosas que no son lo mismo: lo que existe como publicación y lo que tengo en la estantería. El alta se hacía escribiendo título, editorial, número y edición, así que se podían crear tomos que no existían, repetir series con otro nombre o inventar ediciones. Cuando lleguen los huecos y las novedades, se calcularían contra errores de tecleo, no contra lo publicado. Además, el único estado personal era «Lo tengo» y no había forma de marcar que un cómic se había leído.

La decisión es separar Catálogo y Cuenta, identificar las ediciones por EAN/ISBN cuando exista y dejar que la cuenta solo asocie fichas con «Tengo» y «Leído» independientes. El Catálogo es local y propio: se mantiene con alta, edición, baja, importación CSV y conciliación, sin consultar ni copiar catálogos de terceros.

## Qué decidí

1. **Dos planos: Catálogo y Cuenta.** El **Catálogo** guarda colecciones, obras (sagas) y fichas (ediciones o tomos) que existen. La **Cuenta** solo guarda asociaciones a fichas del Catálogo con sus estados personales; no crea ni modifica fichas. Existe una única cuenta local fija, `propietario`, identificada por la clave local.
2. **Dos estados independientes por cuenta y ficha: «Tengo» y «Leído».** `AsociacionCuenta` guarda dos booleanos independientes `Tengo` y `Leido` (etiquetas visibles «Tengo» y «Leído», identificadores del contrato siempre sin tilde). Se permiten las cuatro combinaciones: se puede leer sin tener, tener sin leer, ambas o ninguna. `false/false` borra la asociación sin tocar la ficha ni el Catálogo. La asociación es única por cuenta y ficha y guarda `CuentaId` desde el principio para la fase 5.
3. **Identificación por EAN/ISBN.** `CodigoEan` y `Validacion` normalizan espacios, guiones, ISBN-10 con `x` final y UPC-A a EAN-13, validan el dígito de control y aceptan solo códigos válidos. La búsqueda por código (`GET /api/catalogo/por-codigo/{codigo}`) devuelve la ficha y los estados de la cuenta; un formato inválido da 400 con el motivo en `errors.codigo` y un código válido ausente da 404. No se inventan códigos.
4. **Sin alta libre desde la cuenta.** No existe alta de series ni tomos desde la portada ni desde la cuenta. Las rutas antiguas de series, tomos, búsqueda anterior y «Lo tengo» responden 404 con sesión. El Catálogo solo lo administra el propietario autenticado.
5. **Mantenimiento e importación del Catálogo.** `/api/biblioteca/fichas` ofrece consulta paginada y filtrada, ficha por identificador, alta, edición, baja con confirmación e importación CSV atómica con errores por fila, campo y motivo. La baja devuelve 409 solo si un `Tomo` heredado sigue referenciando la ficha. El CSV de importación tiene cabecera `Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan`; el CSV de siembra de la colección es el formato `Serie,Editorial,Numero,Edicion,Leido`.
6. **«Mi colección» se deriva del Catálogo y de la cuenta.** `GET /api/mi-coleccion` pagina de 24 en 24 y filtra por texto y editorial en el servidor; los grupos agrupan por obra y editorial con sus estados y recuentos. `GET /api/mi-coleccion/{obraId}?editorial=` devuelve el detalle de una obra y editorial. `PUT /api/cuenta/fichas/{id}/estado` guarda los dos estados y valida el cuerpo.
7. **Catálogo enriquecido por edición.** Una misma obra puede tener varias fichas (ediciones o formatos) y la editorial vive en la ficha; el cambio de editorial parte la agrupación. Los tomos únicos se representan con ficha sin número si no se conoce. Los huecos se calculan al mostrar y no se guardan.
8. **Conciliación y cuarentena.** `POST /api/conciliacion` enlaza filas heredadas por EAN/ISBN o por título, editorial y número; es idempotente, conserva `Leido` y crea o actualiza la asociación con `Tengo = true`. Las filas no resueltas quedan en cuarentena de solo lectura (`GET /api/cuarentena`, pantalla en web y Android) con su código y la marca «sin conciliar», sin acciones de escritura. La conciliación no crea fichas.
9. **Migración de la colección heredada.** `RecuperacionDeColeccionHeredada` convierte los `Tomos` heredados sin ficha en fichas del Catálogo reutilizando por EAN o clave natural, enlaza y crea asociaciones `cuenta-migrada` con `Tengo = true` y `Leido = false` solo si no existe asociación; es idempotente y no recrea asociaciones borradas. `ReclamacionDeCuenta` las reclama a la cuenta permitida al arrancar. No se infiere ninguna lectura. Las tablas heredadas `Series` y `Tomos` se conservan temporalmente para migración y conciliación y se retirarán cuando no queden lectores.
10. **Siembra local.** Si la base está vacía, la API carga el CSV montado fuera de Git y asocia todas las fichas a `propietario` con `Tengo = true` y `Leido` según la quinta columna. Si ya hay fichas o filas heredadas, no vuelve a sembrar.
11. **Autenticación y auditoría.** Todo acceso salvo `/health` exige la clave local (`Autenticacion:TokenLocal`); la API no arranca sin ella. Cada escritura deja rastro en `Auditoria` en la misma transacción con la cuenta local o `Origen = sistema` en la siembra.
12. **Búsqueda y lector.** La búsqueda por EAN/ISBN y el lector son la entrada principal en web y Android. En web usa `BarcodeDetector` con respaldo `@zxing/library` empaquetado sin CDN; en Android usa `ZXing.Net.Maui.Controls`, permiso `CAMERA` al pulsar y flujo tras interfaz en `Comicteca.App.Core`. Escanear solo busca y confirma; nunca crea fichas.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Mantener el alta libre de series y tomos | Menos cambios | Mezcla Catálogo y cuenta y permite inventar publicaciones; el propietario lo rechazó |
| Un solo estado «Lo tengo» | Modelo más simple | No permite llevar lecturas ni separar posesión de lectura; se pidieron dos estados independientes |
| Identificar solo por título y editorial | Sin códigos | No distingue ediciones ni formatos y obliga a fusionar por parecido |
| Integrar fuentes externas para llenar el Catálogo | Menos trabajo manual | Añade dependencias, licencias, conflictos y datos de terceros; el propietario decidió un Catálogo propio y la migración local retiró las fuentes externas |
| Guardar el Catálogo en una tabla editable desde la cuenta | Menos pantallas | Vuelve a mezclar planos; la cuenta solo asocia fichas existentes |
| Borrar las tablas heredadas de inmediato | Limpieza | La conciliación y la recuperación aún leen esas filas; se retiran cuando termine la migración real |

## Qué gano y qué pierdo

- **Gano** un Catálogo separado de la posesión, estados independientes, búsqueda por código y una base para huecos y novedades. Todo funciona en local con SQLite, sin servicios externos.
- **Pierdo** la comodidad de un catálogo sincronizado automáticamente: los tomos nuevos se dan de alta o se importan a mano. El coste de mantener el Catálogo es explícito y no depende de webs ajenas.
- **Asumo** que la cuenta local única y la clave compartida son suficientes hasta la fase 5. La retirada física de `Series` y `Tomos` queda pendiente junto con la conciliación de la colección real, las pruebas en dispositivo físico y la cámara real.

## Estado de implementación

Validado en local el 27 de diciembre de 2026 con SQLite y la pila Docker: modelo, migraciones, autenticación local, `/api/mi-coleccion`, detalle de obra, estados de cuenta, búsqueda por código, mantenimiento e importación, conciliación y cuarentena, recuperación de la colección heredada, auditoría, copia y restauración. La colección real se carga desde el CSV montado fuera de GitHub; no se publican sus nombres ni cifras. La web pasa la e2e en Chromium, la privacidad y las cabeceras contra nginx. Android tiene el núcleo en verde (216 pruebas) y el APK compila; la e2e adaptada a la clave local está pendiente de repetir en emulador.

Sigue **Parcial**: faltan conciliar la colección real, retirar físicamente las tablas heredadas, probar los clientes en móvil físico y tableta, la cámara real y la e2e Android con la clave local. La fase 4 (novedades) sigue en diseño sin fuentes externas integradas.
