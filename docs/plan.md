# El plan: de mi portátil a la red de casa

Cinco fases, como montar una tienda: primero el género, luego el local, después el catálogo y el mostrador, más tarde el cartel y al final abrir la puerta a alguien más. Cada fase tiene una condición que se ve a simple vista; si no se cumple, no paso a la siguiente. La migración local de diciembre dejó la aplicación en casa, con Docker y SQLite, sin proveedores externos ni recursos en la nube.

## Fase 1 — Que funcione en mi casa (cerrada el 3 de noviembre de 2026)

**Se cierra cuando** la colección se carga desde el CSV y puedo buscar en el móvil.

- El conjunto de demostración (`data/coleccion.csv`, 65 filas inventadas) se carga en una base SQLite local con migraciones y se mantiene como Catálogo local con asociaciones de cuenta de demostración.
- La web y la API compilan en Release sin avisos, el formato está limpio y las pruebas pasan.
- La pila local con Docker (`api` y `web` en un solo `compose.yaml`) arranca con una clave local y una base SQLite en volumen; se probó el 27 de diciembre de 2026 con `/health`, login web, `/api/mi-coleccion`, cabeceras contra nginx y copia/restauración.
- La colección real del propietario se guarda fuera de Git, se monta en el contenedor con `COMICTECA_CSV` y se siembra en la base local. No se publican nombres, recuentos ni rutas.

## Fase 2 — Tener una dirección propia (sustituida por la migración a Docker local)

**Se cerró con Azure/Static Web Apps el 28 de noviembre de 2026 y la publicación de la fase 2 se retiró del repositorio el 27 de diciembre de 2026.** La aplicación ya no se publica en internet: vive solo en la red de casa con Docker local, sin Static Web Apps, Container Apps, Azure SQL ni Log Analytics. Los workflows de publicación, la carpeta `infra/` con Bicep, los scripts de TLS/SWA y las plantillas de producción se eliminaron; el registro de lo retirado y el motivo están en [`migracion-local.md`](migracion-local.md) y en el [ADR 0022](adr/0022-migracion-a-docker-local.md).

Los recursos de la fase 2 se borraron de la suscripción el 28 de diciembre de 2026, junto con el presupuesto mensual creado por el despliegue, y la comprobación posterior no encontró ninguno asociado a Comicteca; no queda ninguna dependencia de ellos en el código ni en el CI. Las copias y la restauración se hacen ahora en local con `scripts/comicteca-copia`, `scripts/comicteca-restaura` y `scripts/comicteca-probar-restauracion`.

## Fase 3 — Catálogo propio y estados de cuenta (Parcial; modelo completo en local, faltan conciliación real y clientes físicos)

**Se cierra cuando** la colección real está conciliada con el Catálogo, las tablas heredadas se pueden retirar y web y Android funcionan en los dispositivos reales.

- **Modelo canónico.** El [ADR 0020](adr/0020-catalogo-canonico-y-estados-de-cuenta.md) fija el Catálogo local de colecciones, obras y fichas y las asociaciones de cuenta con «Tengo» y «Leído» independientes. El acceso es una clave local con cuenta fija `propietario`; no hay proveedores de identidad externos ni fuentes externas. La API ya no expone las rutas antiguas de series, tomos y «Lo tengo» (responden 404 con sesión).
- **Mantenimiento e importación.** `GET /api/biblioteca/fichas`, ficha por identificador, alta, edición, baja con confirmación e importación CSV atómica con errores por fila y campo están validados en local con SQLite y datos de demostración, en API, web y núcleo Android.
- **Búsqueda por código y lector.** `GET /api/catalogo/por-codigo/{codigo}` normaliza y valida EAN/ISBN y devuelve la ficha con los estados de la cuenta; está validado en local. La búsqueda y el lector son visibles de entrada en web y Android: en web `BarcodeDetector` con respaldo `@zxing/library` 0.21.3 empaquetado sin CDN; en Android permiso `CAMERA` pedido al pulsar, `ZXing.Net.Maui.Controls` 0.10.4 y lector tras interfaz en `Comicteca.App.Core` con caída a entrada manual. Faltan la cámara real en navegador y en móvil físico.
- **Conciliación y cuarentena.** `POST /api/conciliacion` y `GET /api/cuarentena` resuelven por EAN/ISBN o por título, editorial y número, enlazan las confirmadas, crean o actualizan la asociación con `Tengo = true` conservando `Leido`, dejan las no resueltas en cuarentena de solo lectura y son idempotentes. La pantalla de cuarentena está validada en web con la e2e y **Parcial** en Android. Faltan la interfaz para lanzar la conciliación y conciliar la colección real.
- **Datos reales.** La colección real está cargada en la pila local desde el CSV montado fuera de Git; la base se verificó con copia y restauración en un volumen limpio el 27 de diciembre de 2026. La conciliación de la colección real y la retirada física de las tablas heredadas `Series` y `Tomos` siguen pendientes.
- **Clientes.** La web está validada en Chromium a 320–1440 px con sesión local, Catálogo, cuarentena, privacidad y diagnóstico. Android está **Parcial**: 217 pruebas del núcleo en verde y compilación Release; faltan la e2e en emulador con la clave local, el móvil físico y la cámara real.
- **Copia y restauración.** `scripts/comicteca-copia` escribe una copia UTC `0600` en una carpeta `0700` fuera del repositorio; `scripts/comicteca-restaura` reemplaza la base con confirmación; `scripts/comicteca-probar-restauracion` restaura en un volumen limpio y compara integridad, recuentos y huellas SHA-256 por tabla. Validado en local el 27 de diciembre de 2026.

## Fase 4 — Que me avise (Diseño)

**Se cierra cuando** una ejecución diaria encuentra un tomo nuevo de una saga del Catálogo que sigo y me lo dice.

- La decisión de fuentes externas quedó retirada: el Catálogo es propio y se mantiene con alta, edición, importación CSV y conciliación. Para novedades, la alternativa a decidir es una fuente propia o una entrada manual de los tomos anunciados por el propietario; no se integran catálogos de terceros.
- Dos reglas: un número mayor que el último que tengo o he leído es novedad; un salto de dos o más es hueco.
- Ejecución programada local (temporizador del sistema o contenedor con cron) separada de la API, que no duplique avisos y que deje registro de la última vez que salió bien.
- Resumen por correo o Telegram, con credenciales fuera de Git. Nada de esto está implementado.

## Fase 5 — Compartirla (Pendiente)

**Se cierra cuando** dos personas la usan y ninguna ve la colección de la otra.

- Cada cuenta ve lo suyo.
- Es la fase que me da los escenarios de identidad que ahora faltan. El modelo ya guarda `CuentaId` en las asociaciones, pero la autenticación local solo tiene `propietario` y una clave.

## Lo que puede salir mal

| Riesgo | Qué hago |
|---|---|
| La base local se corrompe o se pierde el volumen | Copia fuera del repositorio con `scripts/comicteca-copia`, permisos `0600`/`0700` y prueba de restauración en volumen limpio; no usar `docker compose down -v` sin copia |
| Una clave local se filtra o queda en Git | `.env` ignorado y `0600`; la API no arranca sin clave; Gitleaks y revisión antes de commit; rotar `COMICTECA_CLAVE` invalida las sesiones guardadas |
| La clave viaja en claro por la red de casa | Aceptado solo en la red doméstica; no exponer los puertos 5077/5094 fuera de casa; la clave protege el acceso, no cifra el tráfico |
| La cámara web falla en HTTP por LAN | Contexto seguro del navegador; usar el escáner de Android o la entrada manual del código; probar en navegador y dispositivo reales antes de dar el lector por validado |
| La siembra desde el CSV montado falla o pisa datos | La API no arranca si falta el CSV; solo siembra una base vacía; si ya hay fichas o filas heredadas no vuelve a sembrar; probar la restauración antes de migrar |
| La conciliación o la migración a «Tengo»/«Leído» pierde posesiones o inventa lecturas | `Tengo = true` y `Leido = false` por defecto, cuarentena intacta, copia previa y prueba de restauración; no se infiere ninguna lectura |
| Queda una vía de alta libre en la API o en la portada | Las rutas antiguas de series y tomos responden 404; la cuenta solo asocia fichas y el Catálogo solo lo administra el propietario con la clave local |
| `Leído` y `Tengo` se acoplan y no se puede leer sin tener | Dos booleanos independientes con pruebas de las cuatro combinaciones y de quitar una marca sin tocar la otra |
| Se reintroduce una dependencia de Azure | El código, el CI y la documentación no la incluyen; los recursos de la fase 2 y el presupuesto de suscripción se borraron y comprobaron el 28 de diciembre de 2026 |
| Dos proyectos a medias | El banco de pruebas y esta aplicación son papeles distintos: avanzo en sesiones cortas y no mezclo experimentos |
