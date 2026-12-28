# El plan: de mi portátil a la red de casa

Cinco fases, como montar una tienda: primero el género, luego el local, después el catálogo y el mostrador, más tarde el cartel y al final abrir la puerta a alguien más. Cada fase tiene una condición que se ve a simple vista; si no se cumple, no paso a la siguiente. La migración local de diciembre dejó la aplicación usándose a diario en casa, con Docker y SQLite; el [ADR 0023](adr/0023-autenticacion-doble-modo-y-azure-preparado.md) añade el modo `EntraId` y deja Azure preparado como código, sin recursos desplegados.

## Fase 1 — Que funcione en mi casa (cerrada el 3 de noviembre de 2026)

**Se cierra cuando** la colección se carga desde el CSV y puedo buscar en el móvil.

- El conjunto de demostración (`data/coleccion.csv`, 65 filas inventadas) se carga en una base SQLite local con migraciones y se mantiene como Catálogo local con asociaciones de cuenta de demostración.
- La web y la API compilan en Release sin avisos, el formato está limpio y las pruebas pasan.
- La pila local con Docker (`api` y `web` en un solo `compose.yaml`) arranca con una clave local y una base SQLite en volumen; se probó el 27 de diciembre de 2026 con `/health`, login web, `/api/mi-coleccion`, cabeceras contra nginx y copia/restauración.
- La colección real del propietario se guarda fuera de Git, se monta en el contenedor con `COMICTECA_CSV` y se siembra en la base local. No se publican nombres, recuentos ni rutas.

## Fase 2 — Tener una dirección propia (preparada, sin desplegar)

**Se cerró con Azure/Static Web Apps el 28 de noviembre de 2026 y la publicación se retiró el 27 de diciembre de 2026; el [ADR 0023](adr/0023-autenticacion-doble-modo-y-azure-preparado.md) recupera el código como preparado y solo manual.** La aplicación se usa a diario en la red de casa con Docker local, SQLite y modo `Local`; el código de Azure —`infra/` con Bicep, `compose.prod.yaml`, `compose.imagen.yaml`, scripts de sesión/base/TLS/SWA y workflows `container-publish.yml` y `swa.yml`— está versionado, validado estáticamente y no se despliega con pushes. El registro de la retirada original está en [`migracion-local.md`](migracion-local.md) y el [ADR 0022](adr/0022-migracion-a-docker-local.md).

Los recursos de la fase 2 se borraron de la suscripción el 28 de diciembre de 2026, junto con el presupuesto mensual creado por el despliegue, y la comprobación posterior no encontró ninguno asociado a Comicteca. No hay tenant de Entra ID ni suscripción en uso para Comicteca; cualquier despliegue futuro exige crearlos y configurar los entornos `api`/`swa` y los secretos de GitHub. Las copias y la restauración diarias se hacen en local con `scripts/comicteca-copia`, `scripts/comicteca-restaura` y `scripts/comicteca-probar-restauracion`.

## Fase 3 — Catálogo propio y estados de cuenta (Parcial; modelo completo en local, faltan conciliación real y clientes físicos)

**Se cierra cuando** la colección real está conciliada con el Catálogo, las tablas heredadas se pueden retirar y web y Android funcionan en los dispositivos reales.

- **Modelo canónico.** El [ADR 0020](adr/0020-catalogo-canonico-y-estados-de-cuenta.md) fija el Catálogo local de colecciones, obras y fichas y las asociaciones de cuenta con «Tengo» y «Leído» independientes. El acceso admite clave local en modo `Local` (cuenta fija `propietario`) o Entra ID en modo `EntraId` con una cuenta permitida, según configuración; no hay fuentes externas. La API ya no expone las rutas antiguas de series, tomos y «Lo tengo» (responden 404 con sesión).
- **Mantenimiento e importación.** `GET /api/biblioteca/fichas`, ficha por identificador, alta, edición, baja con confirmación e importación CSV atómica con errores por fila y campo están validados en local con SQLite y datos de demostración, en API, web y núcleo Android.
- **Búsqueda por código y lector.** `GET /api/catalogo/por-codigo/{codigo}` normaliza y valida EAN/ISBN y devuelve la ficha con los estados de la cuenta; está validado en local. La búsqueda y el lector son visibles de entrada en web y Android: en web `BarcodeDetector` con respaldo `@zxing/library` 0.21.3 empaquetado sin CDN; en Android permiso `CAMERA` pedido al pulsar, `ZXing.Net.Maui.Controls` 0.10.4 y lector tras interfaz en `Comicteca.App.Core` con caída a entrada manual. Faltan la cámara real en navegador y en móvil físico.
- **Conciliación y cuarentena.** `POST /api/conciliacion` y `GET /api/cuarentena` resuelven por EAN/ISBN o por título, editorial y número, enlazan las confirmadas, crean o actualizan la asociación con `Tengo = true` conservando `Leido`, dejan las no resueltas en cuarentena de solo lectura y son idempotentes. La pantalla de cuarentena está validada en web con la e2e y **Parcial** en Android. Faltan la interfaz para lanzar la conciliación y conciliar la colección real.
- **Datos reales.** La colección real está cargada en la pila local desde el CSV montado fuera de Git; la base se verificó con copia y restauración en un volumen limpio el 27 de diciembre de 2026. La conciliación de la colección real y la retirada física de las tablas heredadas `Series` y `Tomos` siguen pendientes.
- **Clientes.** La web está validada en Chromium a 320–1440 px con sesión local y con Entra ID mediante emisor de prueba, Catálogo, cuarentena, privacidad y diagnóstico. Android está **Parcial**: 261 pruebas del núcleo en verde el 28 de diciembre de 2026 con los dos modos de sesión; faltan la compilación del APK en el equipo local por falta de Android SDK, la e2e en emulador, el móvil físico, la tableta, la cámara real y la prueba contra un tenant real.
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
- Es la fase que me da los escenarios de identidad que ahora faltan. El modelo ya guarda `CuentaId` en las asociaciones, pero la instalación local solo tiene `propietario` con clave y el modo `EntraId` está limitado a una única cuenta permitida; no hay permisos por rol ni selección de cuenta.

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
| El código de Azure preparado se dispara o se cuela como dependencia diaria | La pila local y el modo `Local` no dependen de Azure; `Autenticacion:Modo` es `Local` por defecto; los workflows `container-publish.yml` y `swa.yml` son solo `workflow_dispatch` sobre `main` con entornos `api`/`swa` y el CI no usa credenciales de Azure. No hay recursos desplegados desde el 28 de diciembre de 2026 |
| Se configura `EntraId` a medias o con un tenant equivocado | La API y la web fallan al arrancar o muestran configuración ausente; la API exige `Authority`, `Audience` y `CuentaPermitida` y, si se informa, lista `ClientesPermitidos` contra `azp`; rechaza `ClientePermitido`; la web exige Authority HTTPS salvo direcciones locales de prueba; los valores no se versionan |
| La clave local se unifica con mal modo y deja la app sin sesión | `Local` sigue siendo el valor por defecto y la e2e web local y la de Entra ID de prueba se ejecutan por separado; Android limpia claves del otro modo al cambiar |
| SQL Server o Azure SQL no están probados contra un servidor real | El proveedor por defecto es SQLite; las migraciones de SQL Server están alineadas con el modelo y la configuración se valida antes de conectar; el despliegue futuro exige prueba de integración y no se presenta como validado |
| Dos proyectos a medias | El banco de pruebas y esta aplicación son papeles distintos: avanzo en sesiones cortas y no mezclo experimentos |
