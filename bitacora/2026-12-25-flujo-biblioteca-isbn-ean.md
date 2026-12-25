# 25 de diciembre de 2026 — Flujo completo de Biblioteca e ISBN/EAN

Entrada ligada al [ADR 0019](../docs/adr/0019-flujo-completo-biblioteca-isbn-ean.md), al [ADR 0018](../docs/adr/0018-biblioteca-fuente-de-verdad.md), al [ADR 0015](../docs/adr/0015-isbn-ean-alta-asistida.md) y a la tabla de [capacidades](../docs/capacidades.md). Recoge el lote que completa las etapas 2 y 3: mantenimiento de la Biblioteca, importación, alta desde ficha, pantallas equivalentes, búsqueda por código y lector local.

## Qué se completa

La etapa 1 dejó el modelo de Biblioteca, la lectura de fichas, el alta de tomo solo con ficha existente, la conciliación y la cuarentena de solo lectura. El mantenimiento de la Biblioteca existía como caso de uso probado en local, sin ruta HTTP ni pantalla. La búsqueda por código estaba en la API y no en los clientes, y la lectura con cámara seguía sin implementar.

Este lote añade:

- **Mantenimiento de Biblioteca por API:** `POST /api/biblioteca/fichas`, `PUT /api/biblioteca/fichas/{id}`, `DELETE /api/biblioteca/fichas/{id}` y `POST /api/biblioteca/importacion`. Usa un puerto propio separado de `ISerieWriter`, valida antes de escribir, trabaja en transacción atómica, normaliza el código con el contrato compartido, actualiza el código derivado de los tomos enlazados al corregir una ficha, bloquea con 409 la baja de una ficha enlazada e importa CSV o JSON de hasta 1 MB. La importación rechazada devuelve 400 `ValidationProblem` con errores agrupados por campo camelCase y textos `Fila N: motivo`; no devuelve 409 y un lote inválido no escribe nada. La web y Android conservan una rama defensiva para la forma antigua `200` con `Importada=false` y `Errores`, que la API actual nunca emite.
- **Alta desde ficha:** `POST /api/biblioteca/fichas/{id}/coleccion` resuelve o crea la serie por título de obra y editorial y añade el tomo enlazado. No crea ni modifica fichas; devuelve 404 si la ficha no existe y 409 si ya está vinculada. La web muestra la confirmación en la serie tras «Lo tengo».
- **Pantallas equivalentes en web y Android:** Biblioteca con búsqueda paginada, ficha, alta, edición, baja con confirmación, importación CSV y «Lo tengo». La búsqueda por código está en la colección y en la Biblioteca. La importación web permite pegar o cargar un archivo de hasta 1 MB y limpia los filtros antes de recargar cuando el lote entra; Android pega el texto CSV (no usa selector de archivo del sistema) y recarga sin filtros de código ni número. Ambas muestran el error del 400 por fila, campo y motivo.
- **Lector local de códigos:** en web, `BarcodeDetector` con respaldo `@zxing/library` 0.21.3 (Apache-2.0) empaquetado y servido desde el propio origen, sin CDN, con `Permissions-Policy: camera=(self)` y la CSP ajustada, pidiendo cámara solo al pulsar «Escanear». En Android, `ZXing.Net.Maui.Controls` 0.10.4 (MIT) con `UseBarcodeReader()` y `CameraBarcodeReaderView` en una página modal, permiso `CAMERA` solicitado solo al pulsar, formatos EAN-13/EAN-8/UPC-A/UPC-E y caída a entrada manual; el flujo vive en `Comicteca.App.Core` tras `IEscannerDeCodigo`. Escanear solo busca y confirma: nunca crea un tomo ni una ficha.
- **Sesión de la web al recargar:** `Autenticacion.cs` normaliza `Autenticacion:AuthoritiesConocidas` de URL completa a `Uri.Authority` para `KnownAuthorities` de MSAL. Antes la web parecía cerrar la sesión al recargar aunque los tokens siguieran en `sessionStorage`; la e2e lo comprueba explícitamente.

## Por qué no se hizo antes

- La etapa 1 acotó el alcance a propósito para no exponer escritura de Biblioteca mientras el modelo aún no estaba aplicado en Azure SQL y la colección real ya vivía allí.
- El alta libre por serie y tomo se sustituyó por la Biblioteca como fuente de verdad en el ADR 0015 revisado y el ADR 0018; el mantenimiento y la importación se dejaron probados en local pero sin endpoint ni pantalla.
- Las migraciones de Biblioteca y Cuarentena siguen sin aplicar en Azure SQL; el script de SQL Server está generado y comprobado por pruebas, pero no ejecutado en el despliegue.
- El lector de códigos se dejó para la etapa 3 porque depende de permisos, librería empaquetada y ajustes de cabeceras y CSP.

## Decisiones que fija

- La Biblioteca es la fuente de verdad; no hay alta libre de tomos.
- La ficha manda y el código del tomo es una copia derivada de solo lectura.
- Un tomo por ficha; la baja de una ficha enlazada se bloquea con 409 y no hay cascada.
- Código canónico EAN-13; ISBN-10 y UPC-A se normalizan y se comprueba el dígito de control.
- Importación atómica; error de validación como 400 `ValidationProblem`, nunca 409 de importación.
- Sin servicios de terceros ni catálogo colaborativo; ni la web ni Android envían vídeo, fotogramas ni imágenes a la API.
- Escanear solo busca y confirma, nunca da de alta.

El detalle, las alternativas y los límites están en el [ADR 0019](../docs/adr/0019-flujo-completo-biblioteca-isbn-ean.md).

## Correcciones tras la revisión

La revisión del lote detectó dos problemas de integridad y varias mejoras de interfaz, corregidos antes de commitear:

- **Colección conservada al editar solo el título:** `ActualizarFichaAsync` solo retira la colección anterior si la obra nueva queda en otra colección; antes podía borrarla aunque la ficha siguiera en ella.
- **Poda de huérfanas en importación:** `PlanImportacionBiblioteca` calcula `ObrasEliminadas` y `ColeccionesEliminadas` después de las correcciones y `ImportarAsync` las elimina en la misma transacción, sin dejar obras o colecciones vacías.
- **Errores 400 por campo, fila y motivo:** el contrato compartido parsea `ProblemDetails` en `Formato.ProblemaApi`/`LeerProblemaAsync`, `ErrorApiException.Errores` transporta la lista y web y Android la muestran en lugar de un mensaje plano.
- **Limpieza tras importar en Android:** se limpian `FiltroCodigo`, `FiltroNumero` y `ErrorFiltro` y se recarga sin filtros de código ni número; el ejemplo de CSV usa comas. Abrir o cerrar el panel de importación limpia también `ErrorImportacion`, `MensajeImportacion`, `ErroresImportacion` y `HayErroresImportacion`.
- **Cancelación al leer errores:** `Formato.LeerProblemaAsync` y `LeerErrorAsync` aceptan y propagan `CancellationToken` hasta `ReadAsStringAsync`, y `ClienteApi` y la carga de filtros de la web pasan el suyo; se añadió una prueba de cancelación en `ErroresTests`.
- **Alineación con `main`:** el lote se rebasó sobre `2053416`, que integra `#100` (`porPagina`) y `#101`, y el puerto de lectura mantiene sus tres métodos.

## Evidencia local

- **Suite .NET:** 402 pruebas en verde en Release (`Comicteca.Tests` 333 y `Comicteca.Client.Tests` 69), incluidas `MantenimientoBibliotecaApiTests` para cierre de rutas nuevas, importación 400 sin 409, alta desde ficha, edición y baja, y las pruebas del contrato compartido.
- **Núcleo Android:** `Comicteca.App.Tests` 197 pruebas en verde, incluidas Biblioteca, «Lo tengo», búsqueda por código, escáner falso y el caso de importación con 400.
- **Compilación Android Release:** `dotnet build src/Comicteca.App/Comicteca.App.csproj -c Release -f net10.0-android` con SDK y JDK 21, AOT y trimming, termina con 0 errores y 0 avisos.
- **E2E web:** 156 comprobaciones en verde el 25 de diciembre de 2026 contra la pila local aislada con el emisor OIDC de prueba. Cubre Biblioteca, ficha, alta, edición, baja con confirmación, importación inválida y válida, «Lo tengo», búsqueda por código, permiso de cámara pedido solo al pulsar, denegación con entrada manual y que la sesión sobrevive a recargar.
- **Cabeceras:** `tests/e2e/prueba-cabeceras.js` se actualizó, pero contra el servidor de desarrollo local falla en `X-Content-Type-Options: nosniff` porque ese servidor no aplica las cabeceras de nginx; queda pendiente validarla contra contenedor o perfil de producción.
- **E2E Android:** la última pasada cerrada sigue siendo la de 54 comprobaciones del 22 de diciembre de 2026; no se ha repetido con las pantallas y el lector nuevos.

## Qué sigue pendiente

1. **Navegador real:** permiso de cámara bajo `Permissions-Policy: camera=(self)` y la CSP ajustada, `BarcodeDetector` y respaldo empaquetado, cámara trasera, apagado al terminar y caída a entrada manual. Las pruebas automáticas simulan cámara o denegación, pero no acreditan la lectura real.
2. **Móvil Android real:** diálogo de permiso `CAMERA`, denegación permanente y vuelta a ajustes, lectura local en cómics con ZXing.Net.Maui, comportamiento del APK con AOT/trimming y caída a entrada manual. El emulador no acredita la cámara ni el rendimiento.
3. **Azure SQL:** aplicar las migraciones de Biblioteca y Cuarentena y conciliar la colección real con autorización y credenciales del propietario; comprobar el mantenimiento, la importación y el alta desde ficha contra la base real sin publicar datos ni recuentos.
4. **Cierre de la evidencia local:** repetir la e2e Android con las pantallas nuevas, validar `prueba-cabeceras.js` contra nginx/contenedor y medir la cobertura nueva de los clientes.
