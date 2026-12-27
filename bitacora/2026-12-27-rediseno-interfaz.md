# 27 de diciembre de 2026 — Rediseño de interfaz sobre la identidad 2.3.0

Entrada ligada a [`DESIGN.md`](../DESIGN.md) y a la tabla de [capacidades](../docs/capacidades.md). Cierra la implementación y medición en web del rediseño de Comicteca; Android queda **Parcial** por falta de captura real. No se publican datos, nombres ni cifras de la colección real.

## Qué se hizo

- **Especificación previa y aprobada.** `DESIGN.md` fija la paleta operativa ampliada, el tema oscuro, un único acento de marca, superficies de hover y selección, tintes de estado al 18 %, la regla de que `--line-strong` solo se usa sobre superficie estática y el catálogo de componentes y pantallas equivalentes para web y Android.
- **Capa de identidad global.** `identidad` sube a **2.3.0** con los componentes `ui-*` y documentos regenerados, verificado con `verificar.py`, `preview.py --check` y 22 pruebas de `core/identidad-tokens`. La copia de `wwwroot/identidad/` no se edita a mano: se sincroniza desde el paquete y se comprueba por huellas `SHA256SUMS`. La etiqueta `identidad-v2.3.0` aún no se ha publicado en remoto.
- **Web.** Las seis pantallas base, los estados vacíos y de sesión, los estados de interacción, el panel de filtros en carga fresca, los formularios de código y filtros independientes del Catálogo, los diálogos, el menú de la cuenta y la pantalla de Privacidad siguen la misma especificación; los estilos específicos viven en `app.css` y los textos compartidos en `Comicteca.Client`. Los dos formularios del Catálogo tienen manejadores separados: un número inválido en filtros no bloquea la búsqueda por código y «Aplicar filtros» no reenvía ni valida el código escrito.
- **Android.** `Colors.xaml`, `Styles.xaml`, las páginas de «Mi colección», Obra, Catálogo, Cuarentena, Diagnóstico y Privacidad, la cabecera con menú superpuesto y la navegación se alinean con los mismos tokens y patrones; los filtros y las fuentes del Catálogo empiezan plegados y el pie se retira. El núcleo mantiene sus pruebas y la e2e se reescribió para el flujo nuevo.

## Resultado observado

- **Pruebas .NET:** **458 en verde** (387 de la API y el dominio y 71 del contrato compartido); `dotnet build -c Release -warnaserror` y `dotnet format --verify-no-changes` sin avisos ni cambios.
- **Núcleo Android:** **245 pruebas en verde** en Linux.
- **E2E web:** **184 comprobaciones en verde** en Chromium con sesión, CSV sintético de 30 fichas y pila fresca, incluidas las nuevas de independencia de búsqueda por código y filtros; **25 comprobaciones de privacidad** en verde. Las comprobaciones de cabeceras contra contenedor o perfil de producción siguen pendientes.
- **Medición web:** 30 combinaciones base en 6 pantallas a 320, 375, 768, 1024 y 1440 px, 40 capturas y 160 comprobaciones de 8 estados vacíos o de sesión, 20 capturas y 65 comprobaciones de 4 estados de interacción, 30 comprobaciones de líneas (65ch/68ch), 10 capturas de panel de filtros en carga fresca, zoom al 200 %, `prefers-reduced-motion`, recorrido de teclado con 35/35 focos visibles, menú y diálogo con teclado y trampa de foco, y **56 pares de contraste sobre píxel con 0 fallos**.
- **Veredicto de `revisor-visual` (web):** **Apta** el 27 de diciembre de 2026, sin hallazgos bloqueantes, altos, medios ni bajos, tras corregir el único hallazgo Bajo de la ronda anterior y repetir la e2e.
- **Android en emulador:** el APK del modelo nuevo y el rediseño se compiló y la e2e Android pasó **84 comprobaciones en verde** en el emulador API 35, con menú superpuesto, filtros y fuentes plegables, Privacidad, estados de cuenta y cuarentena.

## Qué sigue pendiente

1. **Publicación de la identidad:** llevar `identidad` a la versión 2.3.0 con su etiqueta y actualizar los consumidores y huellas cuando esté publicado el paquete.
2. **Android real:** login con la cuenta real, móvil físico y tableta, cámara real, comportamiento con `FLAG_SECURE`, AOT/trimming en ejecución y captura visual; mientras tanto Android sigue **Parcial**.
3. **Web real:** prueba en navegador y móvil reales, cámara real, Safari y lector de pantalla; validar `prueba-cabeceras.js` en contenedor o perfil de producción.
4. **Resto del producto:** conciliación real en Azure SQL y su interfaz, fuentes reales configuradas fuera del repositorio, rollback del despliegue y retirada física de las tablas antiguas.
