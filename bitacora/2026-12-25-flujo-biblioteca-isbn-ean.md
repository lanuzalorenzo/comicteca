# 25 de diciembre de 2026 — Flujo completo de Biblioteca e ISBN/EAN

Entrada ligada al [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md), que consolida los ADR 0015, 0018, 0019 y 0021, y a la tabla de [capacidades](../docs/capacidades.md). Recoge el lote que completa las etapas 2 y 3: mantenimiento de la Biblioteca, importación, alta desde ficha, pantallas equivalentes, búsqueda por código y lector local.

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
- El alta libre por serie y tomo se sustituyó por la Biblioteca como fuente de verdad en el ADR 0020 (que consolidó los ADR 0015, 0018, 0019 y 0021); el mantenimiento y la importación se dejaron probados en local pero sin endpoint ni pantalla.
- Las migraciones de Biblioteca y Cuarentena siguen sin aplicar en Azure SQL; el script de SQL Server está generado y comprobado por pruebas, pero no ejecutado en el despliegue.
- El lector de códigos se dejó para la etapa 3 porque depende de permisos, librería empaquetada y ajustes de cabeceras y CSP.

## Decisiones que fija

> Las decisiones de esta lista son las del lote del 25 de diciembre de 2026. El [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) consolidado las amplía después: el Catálogo local pasa a ser caché de fuentes externas, la cuenta usa `Tengo` y `Leído` independientes y la posesión ya no vive en `Tomo`.

- La Biblioteca es la fuente de verdad local; no hay alta libre de tomos.
- La ficha manda y el código del tomo es una copia derivada de solo lectura.
- Un tomo por ficha; la baja de una ficha enlazada se bloquea con 409 y no hay cascada.
- Código canónico EAN-13; ISBN-10 y UPC-A se normalizan y se comprueba el dígito de control.
- Importación atómica; error de validación como 400 `ValidationProblem`, nunca 409 de importación.
- Sin servicios de terceros ni catálogo colaborativo; ni la web ni Android envían vídeo, fotogramas ni imágenes a la API.
- Escanear solo busca y confirma, nunca da de alta.

El detalle, las alternativas y los límites están en el [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md).

## Correcciones tras la revisión

La revisión del lote detectó dos problemas de integridad y varias mejoras de interfaz, corregidos antes de commitear:

- **Colección conservada al editar solo el título:** `ActualizarFichaAsync` solo retira la colección anterior si la obra nueva queda en otra colección; antes podía borrarla aunque la ficha siguiera en ella.
- **Poda de huérfanas en importación:** `PlanImportacionBiblioteca` calcula `ObrasEliminadas` y `ColeccionesEliminadas` después de las correcciones y `ImportarAsync` las elimina en la misma transacción, sin dejar obras o colecciones vacías.
- **Errores 400 por campo, fila y motivo:** el contrato compartido parsea `ProblemDetails` en `Formato.ProblemaApi`/`LeerProblemaAsync`, `ErrorApiException.Errores` transporta la lista y web y Android la muestran en lugar de un mensaje plano.
- **Limpieza tras importar en Android:** se limpian `FiltroCodigo`, `FiltroNumero` y `ErrorFiltro` y se recarga sin filtros de código ni número; el ejemplo de CSV usa comas. Abrir o cerrar el panel de importación limpia también `ErrorImportacion`, `MensajeImportacion`, `ErroresImportacion` y `HayErroresImportacion`.
- **Cancelación al leer errores:** `Formato.LeerProblemaAsync` y `LeerErrorAsync` aceptan y propagan `CancellationToken` hasta `ReadAsStringAsync`, y `ClienteApi` y la carga de filtros de la web pasan el suyo; se añadió una prueba de cancelación en `ErroresTests`. `EnviarAsync` libera la respuesta en `finally` aunque la lectura del error se cancele.
- **Cobertura del núcleo Android:** el generador de `LoggerMessage` añadió líneas de `Logging.g.cs` que hundían la cobertura al 66,66 %; `RegistroEventos` se marca con `ExcludeFromCodeCoverage` y se añadieron 22 pruebas —21 de `BibliotecaViewModel` para `Configurar`, edición, paginación, filtros, borrado, conflictos e importación, y una de `ClienteApi` para comprobar que la respuesta de error se libera al cancelar su lectura—, con lo que la cobertura medida queda en 85,43 % en `Comicteca.App.Core` con 219 pruebas (umbral 70 %). `Comicteca.Client` queda en 86,86 % con 69 pruebas (umbral 80 %).
- **Alineación con `main`:** el lote se rebasó sobre `2053416`, que integra `#100` (`porPagina`) y `#101`, y se fusionó con `#104` (`6d564ef`, sufijo de revisión de `deploy-api`); la corrección de cobertura se rebasa sobre `#106` (`b6bd408`) y `#107` (`ad12764`); el puerto de lectura mantiene sus tres métodos.

## Evidencia local

- **Suite .NET:** 407 pruebas en verde en Release (`Comicteca.Tests` 338 y `Comicteca.Client.Tests` 69), incluidas `MantenimientoBibliotecaApiTests` para cierre de rutas nuevas, importación 400 sin 409, alta desde ficha, edición y baja, y las pruebas del contrato compartido.
- **Núcleo Android:** `Comicteca.App.Tests` 219 pruebas en verde, incluidas Biblioteca, «Lo tengo», búsqueda por código, escáner falso, el caso de importación con 400 y las 22 pruebas nuevas de cobertura de `BibliotecaViewModel` y `ClienteApi`.
- **Compilación Android Release:** `dotnet build src/Comicteca.App/Comicteca.App.csproj -c Release -f net10.0-android` con SDK y JDK 21, AOT y trimming, termina con 0 errores y 0 avisos.
- **E2E web:** 156 comprobaciones en verde el 25 de diciembre de 2026 contra la pila local aislada con el emisor OIDC de prueba. Cubre Biblioteca, ficha, alta, edición, baja con confirmación, importación inválida y válida, «Lo tengo», búsqueda por código, permiso de cámara pedido solo al pulsar, denegación con entrada manual y que la sesión sobrevive a recargar.
- **Cabeceras:** `tests/e2e/prueba-cabeceras.js` se actualizó, pero contra el servidor de desarrollo local falla en `X-Content-Type-Options: nosniff` porque ese servidor no aplica las cabeceras de nginx; queda pendiente validarla contra contenedor o perfil de producción.
- **Cobertura:** 86,86 % de línea en `Comicteca.Client` con 69 pruebas (umbral 80 %) y 85,43 % en `Comicteca.App.Core` con 219 pruebas (umbral 70 %, excluido el código generado de los eventos de registro), medidos en local el 25 de diciembre de 2026; el núcleo pasó del 66,66 % que dejaba `Logging.g.cs` al 77,95 % al excluir los eventos de registro y al 85,43 % al añadir 22 pruebas nuevas.
- **E2E Android:** la última pasada cerrada sigue siendo la de 54 comprobaciones del 22 de diciembre de 2026; no se ha repetido con las pantallas y el lector nuevos.

## Qué sigue pendiente

1. **Navegador real:** permiso de cámara bajo `Permissions-Policy: camera=(self)` y la CSP ajustada, `BarcodeDetector` y respaldo empaquetado, cámara trasera, apagado al terminar y caída a entrada manual. Las pruebas automáticas simulan cámara o denegación, pero no acreditan la lectura real.
2. **Móvil Android real:** diálogo de permiso `CAMERA`, denegación permanente y vuelta a ajustes, lectura local en cómics con ZXing.Net.Maui, comportamiento del APK con AOT/trimming y caída a entrada manual. El emulador no acredita la cámara ni el rendimiento.
3. **Azure SQL:** aplicar las migraciones de Biblioteca y Cuarentena y conciliar la colección real con autorización y credenciales del propietario; comprobar el mantenimiento, la importación y el alta desde ficha contra la base real sin publicar datos ni recuentos.
4. **Cierre de la evidencia local:** repetir la e2e Android con las pantallas nuevas y validar `prueba-cabeceras.js` contra contenedor o perfil de producción.
