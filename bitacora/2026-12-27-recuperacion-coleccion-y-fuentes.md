# 27 de diciembre de 2026 — Recuperación de la colección heredada y fuentes explicadas

Entrada ligada al [ADR 0020](../docs/adr/0020-catalogo-canonico-y-estados-de-cuenta.md) y a la tabla de [capacidades](../docs/capacidades.md). Corrige la desaparición de la colección migrada tras el cambio al catálogo canónico y hace legible la sección de fuentes del Catálogo.

## Qué cambia

- **Recuperación al arrancar.** `RecuperacionDeColeccionHeredada.RecuperarAsync` se ejecuta después de `CsvSeeder` y antes de `ReclamacionDeCuenta`. Convierte los `Tomos` heredados con `FichaBibliotecaId` nulo en fichas del Catálogo —reutilizando la ficha existente por EAN o clave natural única, sin emparejar al azar cuando la clave es ambigua, y creando la colección «Colección migrada» si hace falta—, enlaza cada `Tomo`, transfiere el código EAN del duplicado a la ficha existente, limpia `NumeroHeredado` y `EdicionHeredada`, elimina los duplicados sin enlace y crea una asociación `cuenta-migrada` con `Tengo = true` y `Leido = false` solo si la ficha no tiene asociación. Es idempotente y no recrea asociaciones borradas. La reclamación posterior pasa esas asociaciones a la cuenta permitida.
- **Fuentes explicadas y secundarias en `/biblioteca`.** La sección de fuentes queda debajo del Catálogo, con la explicación de qué son y qué no hacen: actualizan el Catálogo y no recuperan la colección personal. Cuando no hay fuentes activas no aparece el botón de sincronizar y, cuando no hay fuentes configuradas, no se muestran cabeceras vacías de conflictos ni ejecuciones; una fuente inactiva tampoco ofrece «Sincronizar». La explicación y la ayuda viven en `Comicteca.Client/Fuentes.cs` para web y Android.
- **Carga del Catálogo sin esperar a las fuentes.** La consulta del Catálogo y las de fuentes, conflictos y ejecuciones se lanzan en paralelo; la sección de fuentes se actualiza cuando llega su respuesta y no bloquea el listado. En la portada «Mi colección» queda un único resumen y se oculta mientras carga; el foco programático de los titulares no dibuja recuadro.
- **Web y Android en el mismo lote.** `BibliotecaViewModel` y `BibliotecaPage.xaml` incorporan las mismas propiedades de visibilidad y los mismos textos que la web, y las pruebas del contrato y del núcleo cubren los textos y las condiciones de fuentes activas, conflictos y ejecuciones.
- **Revisión de diseño aplicada a web y Android.** Se corrigen los hallazgos de la especificación de interfaz: una fuente inactiva deja de mostrar «Inactiva» dos veces; el error de fuentes ofrece «Reintentar fuentes» con texto compartido en `Comicteca.Client/Fuentes.cs` y comando en el ViewModel Android; «Sincronizar fuentes» pasa a botón secundario; las tarjetas secundarias usan el borde `--line` y la escala de espaciado de 4; el foco de `BotonSecundario` en Android mantiene el fondo y marca el borde en 2 px; los textos informativos de Android suben a 12 px; la sección de fuentes lleva `aria-busy` y cargador con `ActivityIndicator`; el estado de carga vacío deja de reservar altura; y se mantiene un único resumen en la portada. Todo ello queda **Parcial** hasta medirlo con capturas reales a 320, 375, 768, 1024 y 1440 px.
- **E2E web.** `tests/e2e/prueba-web.js` añade comprobaciones de la explicación de fuentes, del estado sin fuentes configuradas y de la ausencia de cabeceras vacías.

## Evidencia local (27 de diciembre de 2026)

- **Build y formato:** `dotnet build Comicteca.slnx -c Release -warnaserror` y `dotnet format Comicteca.slnx --verify-no-changes --no-restore` sin errores ni avisos.
- **Suite .NET:** 450 pruebas en verde en Release: 379 de `Comicteca.Tests` —incluidas las 8 de `RecuperacionColeccionHeredadaTests`— y 71 de `Comicteca.Client.Tests`.
- **Núcleo Android:** 241 pruebas de `tests/Comicteca.App.Tests` en verde en Linux.
- **Secretos:** `gitleaks detect --source . --redact --verbose --exit-code 2` sin hallazgos sobre 163 commits.
- **E2E web:** 178 comprobaciones en verde en local el 27 de diciembre de 2026 contra la pila aislada con el emisor OIDC de prueba, incluidas las de la explicación de fuentes, el estado sin fuentes configuradas y la ausencia de cabeceras vacías; `node --check` pasa. Las 25 comprobaciones de privacidad se repitieron en verde el 27 de diciembre de 2026.
- **Android:** el XAML no se ha compilado y la e2e Android reescrita no se ha ejecutado en este entorno por falta de SDK y JDK de Android.

## Qué sigue pendiente

1. **Azure SQL y colección real:** con autorización explícita y copia verificada, comprobar `__EFMigrationsHistory` y el estado de `Series`, `Tomos`, `FichasBiblioteca` y `AsociacionesCuenta`, y verificar que la recuperación deja la colección visible con `Tengo = true` y `Leido = false` sin perder posesiones ni inventar lecturas. No se ha tocado Azure en este lote.
2. **Fuentes reales:** configurar fuera del repositorio las fuentes reales y probar su descarga, sincronización y conflictos sin versionar URL, selectores ni tokens.
3. **Clientes reales:** compilar el APK y ejecutar la e2e Android; validar las pantallas y la cámara en navegador y móvil físicos.
4. **Cabeceras y rendimiento:** validar `prueba-cabeceras.js` en contenedor o perfil de producción y medir el arranque en frío y las lecturas antes de decidir cambios en `minReplicas` o `autoPauseDelay`.
