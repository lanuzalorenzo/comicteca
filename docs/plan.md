# El plan: de mi portátil a internet

Cinco fases, como montar una tienda: primero el género, luego el local, después el catálogo y el mostrador, más tarde el cartel y al final abrir la puerta a alguien más. Cada fase tiene una condición que se ve a simple vista; si no se cumple, no paso a la siguiente.

## Fase 1 — Que funcione en mi casa (cerrada el 3 de noviembre de 2026)

**Se cierra cuando** la colección se carga desde el CSV y puedo buscar en el móvil.

- El conjunto de demostración cargado desde el CSV y mantenido como Catálogo canónico con asociaciones de cuenta de demostración, en local.
- 5 pruebas en verde en el cierre y compilación sin avisos; la pasada local del 26 de diciembre de 2026 cerró con 382 pruebas .NET (314 de la API y el dominio y 68 del contrato compartido) y 214 del núcleo Android, con 175 comprobaciones e2e web y 25 de privacidad en verde; la e2e Android quedó actualizada para el modelo nuevo pero no se ha ejecutado en este entorno.
- La lectura y el mantenimiento del Catálogo por API —ficha por identificador y búsqueda por EAN/ISBN, título, colección, editorial o número— están **Parcial** en las etapas 1 y 2 de los ADR 0015, 0018 y 0019: contrato y endpoints validados en local el 22 de diciembre de 2026; el lote del 25 de diciembre añadió las pantallas de Catálogo en web y Android —consulta, ficha, alta, edición, baja con confirmación e importación CSV—, y el del 26 de diciembre retiró el alta desde ficha y el texto visible lo renombró a Catálogo. Falta la prueba en navegador y móvil reales y aplicar las migraciones en Azure SQL.
- El alta de tomo desde ficha se retiró el 26 de diciembre de 2026: `POST /api/biblioteca/fichas/{id}/coleccion` responde 404 y la cuenta asocia fichas existentes con `Tengo` y `Leído`. El modelo transitorio `Serie`/`Tomo` se conserva solo para migrar y conciliar; las entidades y pruebas heredadas no se exponen en la API nueva.
- La búsqueda por código y el lector con cámara están **Parcial**: `GET /api/catalogo/por-codigo/{codigo}` devuelve la ficha del Catálogo con los estados de la cuenta y se valida en local el 26 de diciembre; la búsqueda y el escáner son visibles de entrada en web y Android y el lector sigue siendo local —`BarcodeDetector` con respaldo `@zxing/library` 0.21.3 empaquetado sin CDN en web; permiso `CAMERA` pedido al pulsar, `ZXing.Net.Maui.Controls` 0.10.4 y lector tras interfaz en Core en Android, con caída a entrada manual—. Faltan probar la cámara real en navegador y móvil físico y ejecutar la e2e Android en el emulador.
- La conciliación de la colección con el Catálogo está **Parcial**: caso de uso, lector CSV, cuarentena de solo lectura y endpoints `POST /api/conciliacion` y `GET /api/cuarentena` validados en local con SQLite temporal y el CSV de demostración; resuelve por EAN/ISBN o por título, editorial y número, enlaza las confirmadas, crea o actualiza la asociación de cuenta con `Tengo = true` conservando `Leido`, conserva las no resueltas en cuarentena con su código y la marca «sin conciliar», retira la entrada obsoleta si se resuelve más tarde, no crea fichas de Catálogo y es idempotente; la pantalla de cuarentena está **Validado** en web con la e2e del 22 de diciembre de 2026 y **Parcial** en Android; faltan la interfaz para lanzar la conciliación, aplicar las migraciones en Azure SQL y conciliar la colección real.
- Sin desplegar y sin que los datos salgan de este repositorio.

## Fase 2 — Tener una dirección propia (Validado; desplegada el 2026-11-28)

**Se cierra cuando** una dirección privada sirve la aplicación con los mismos datos y el coste medido del mes no tiene gasto de la aplicación: el único gasto aceptado es el puntual de verificar la copia del respaldo.

- La pantalla en Static Web Apps, en su plan gratuito.
- La web tiene su `staticwebapp.config.json`, el preparador y el workflow `SWA`, que publica de forma automática en cada fusión a `main`; el entorno solo admite despliegues desde `main`. La web está publicada el 28 de noviembre de 2026 y medida el 29.
- La API en un contenedor sobre Container Apps y la base en Azure SQL, en la oferta gratuita, con auto-pausado al agotar la cuota.
- El ensayo sin coste en local con Docker está hecho: el mismo código y los mismos estáticos, con los datos en un volumen. Tras adoptar los controles compartidos se repitió el 6 de noviembre de 2026 con un token con `read:packages`: API y web en healthy, `/health` sano, web 200 y 20 series. El ensayo con los valores del tenant sigue **Parcial**.
- Agrupación de conexiones desactivada, para que la base pueda auto-pausar en lugar de gastar la cuota en dos días.
- Migraciones en lugar de crear la base de golpe: el conjunto de SQLite ya está y el de Azure SQL también, en su propio proyecto; al desplegar se aplican.
- Entrada con Entra ID.
- Prueba: la consulta de Cost Management del mes —0 € de aplicación y 0,06 € de vCore el 29 de noviembre de 2026, día de las restauraciones— y esta matriz actualizada. La factura no es accesible con los permisos de la cuenta.
- La IaC está en [`infra/`](../infra/README.md): se compila y se escanea en el CI y está desplegada en `rg-comicteca-dev` desde el 28 de noviembre de 2026; la base tiene la colección real del propietario desde ese día, la prueba de sesión real quedó hecha el 29 de noviembre de 2026, ese mismo día se restauró la copia automática de la base y se comprobó con el mismo recuento, y el gasto medido del mes fue de 0 € de aplicación más 0,06 € puntuales atribuidos a la verificación de la copia.
- La publicación de la web la desencadena cada fusión en `main`, por decisión mía; el despliegue de la API se añade al mismo flujo con la imagen firmada y quedó validado en el run 51850200762 de `main` el 25 de diciembre de 2026; el rollback sigue sin ejercitarse (**Parcial**). Crear recursos nuevos o cambiar la infraestructura sigue exigiendo mi autorización explícita.

La decisión y sus números están en el [ADR 0003](adr/0003-hospedaje-de-la-api.md).

## Fase 3 — Catálogo propio y estados de cuenta (Parcial; primer lote implementado el 26 de diciembre de 2026)

**Se cierra cuando** el Catálogo canónico de sagas y tomos se mantiene solo desde administración y una cuenta asocia cualquier ficha con «Tengo» y «Leído» —independientes, también leído sin tenerlo— desde la búsqueda visible por EAN/ISBN o escáner, sin alta libre en la portada ni series de cuenta.

- **Catálogo en piedra, mantenido como proveedor propio.** El actual plano de Biblioteca pasa a llamarse **Catálogo** en la interfaz y la documentación de producto: colecciones, obras (sagas) y fichas (ediciones o tomos) que existen. Solo cambia por la administración del propietario —importación y mantenimiento existentes—, nunca desde la cuenta. No hay proveedor externo de metadatos ni catálogo colaborativo; si se plantea uno, va en otro ADR con fuente, licencia y datos.
- **La cuenta solo asocia fichas.** Cada asociación de cuenta a ficha guarda dos booleanos independientes, `Tengo` y `Leido` (etiquetas visibles «Tengo» y «Leído», identificadores del contrato sin tilde), con las cuatro combinaciones válidas y únicas por cuenta y ficha. Se puede marcar «Leído» sin «Tengo»; quitar las dos marcas borra la asociación. No se guardan fechas, progreso ni relecturas en este lote. La vista «Mi colección» se deriva del Catálogo y agrupa por saga u obra y editorial; no hay series ni tomos de colección editables.
- **Sin alta libre ni creación de catálogo desde la cuenta.** Desaparece «Nueva serie» de la portada de web y Android y se retiran del contrato `POST /api/series`, `POST /api/series/{id}/tomos`, `DELETE /api/series/{id}`, `DELETE /api/series/{id}/tomos/{tomoId}` y `POST /api/biblioteca/fichas/{id}/coleccion`. El mantenimiento del Catálogo —consulta, alta, edición, baja e importación— queda como administración separada, con la misma autenticación. Si una ficha no está, se explica y se indica administración; escanear nunca crea.
- **EAN/ISBN y escáner visibles de entrada.** La portada de web, donde hoy queda escondido en el panel «Filtros», y la de Android, que ya lo muestra arriba, muestran el campo de código normalizado y «Escanear» desde el primer momento; la búsqueda por texto queda como vía secundaria. La ficha muestra los dos estados para marcarlos o desmarcarlos. El lector sigue siendo local, pide permiso de cámara solo al pulsar y cae a entrada manual.
- **Modelo preparado para varias cuentas.** La asociación guarda el identificador de cuenta del token desde el primer lote, aunque la autorización siga siendo una lista de uno hasta la fase 5. No se abre la aplicación a varias cuentas en esta fase.
- **Migración sin inventar lecturas.** Cada `Tomo` enlazado de la colección actual pasa a asociación de la cuenta permitida con `Tengo = true` y `Leido = false`; la cuarentena y las filas no conciliadas se conservan y no se convierten en asociaciones. Las migraciones se generan para SQLite y SQL Server y se prueban en local; aplicarlas en Azure SQL exige autorización, credenciales y copia verificada del propietario, sin publicar cifras ni nombres. El orden es aplicar primero las migraciones de Biblioteca y Cuarentena, conciliar después la colección real en Azure SQL y solo entonces aplicar las migraciones de asociaciones sobre los `Tomo` ya enlazados. Las tablas antiguas de colección se retiran cuando ya no las lea ningún cliente.
- **Mismo lote en web y Android.** Contrato compartido en `Comicteca.Client` para asociaciones, «Mi colección» y separación de administración; pantallas equivalentes, pruebas .NET y del núcleo Android, e2e web y recorrido en emulador, y después navegador y móvil reales. El estado queda **Parcial** hasta la migración en Azure SQL y las pruebas reales.
- **Primer lote implementado el 26 de diciembre de 2026, en estado Parcial.** El [ADR 0020](adr/0020-catalogo-canonico-y-estados-de-cuenta.md) fija la decisión: `AsociacionCuenta` con `Tengo` y `Leido` independientes, `GET /api/mi-coleccion`, `GET /api/mi-coleccion/{obraId}?editorial=`, `PUT /api/cuenta/fichas/{id}/estado` y `GET /api/catalogo/por-codigo/{codigo}`; se retiraron las rutas de series, tomos y alta desde ficha; la migración `AsociacionesCuenta` crea la tabla y rellena desde los `Tomo` enlazados con `Tengo = true` y `Leido = false`, y la API reclama al arrancar las filas del marcador `cuenta-migrada`. La web y el núcleo Android tienen «Mi colección», detalle de obra y Catálogo; en local quedaron en verde 382 pruebas .NET, 214 del núcleo Android, 175 comprobaciones e2e web y 25 de privacidad, y la solución compila sin avisos. Sigue **Parcial** hasta revisar el diff, aplicar las migraciones en Azure SQL con copia verificada y probar los clientes reales; la e2e Android actualizada y la compilación XAML no se han podido ejecutar en este entorno.

## Fase 4 — Que me avise (Diseño)

**Se cierra cuando** una ejecución diaria encuentra un tomo nuevo de una saga del Catálogo que sigo y me lo dice.

- Leo las novedades de Norma, Planeta, Ivrea y Panini, que son la mayoría de mi colección.
- Dos reglas: un número mayor que el último que tengo o he leído es novedad; un salto de dos o más es hueco.
- Ejecución programada en Functions, con un timer trigger (disparador por tiempo) separado de la API, que no duplique avisos y que deje registro de la última vez que salió bien.
- Resumen por correo o Telegram.

## Fase 5 — Compartirla (Pendiente)

**Se cierra cuando** dos personas la usan y ninguna ve la colección de la otra.

- Cada cuenta ve lo suyo.
- Es la fase que me da los escenarios de identidad que ahora faltan.

## Lo que puede salir mal

| Riesgo | Qué hago |
|---|---|
| Cambiar de motor obliga a migraciones nuevas | Las genero por proveedor y las pruebo antes de desplegar |
| La lectura de novedades se rompe cuando una editorial cambia su web | Empiezo por dos fuentes y aviso del fallo en vez de callarlo |
| Dos proyectos a medias | El banco de pruebas y esta aplicación son papeles distintos: avanzo en sesiones cortas y no mezclo experimentos |
| Una factura inesperada en Azure | Auto-pausado, aviso de presupuesto y un grupo de recursos que se borra entero |
| La base no se auto-pausa y agota la cuota | Agrupación de conexiones desactivada y aviso al 10 % de los vCore-s |
| Los registros o el registro de imágenes generan factura | Alerta de presupuesto, retención corta y un registro que se pueda cambiar sin tocar la aplicación |
| La cámara o la librería de lectura fallan en un navegador o móvil concreto | Entrada manual del código siempre disponible, respaldo empaquetado en web y caída a manual en Android; probar en navegador y dispositivo reales antes de dar el lector por validado |
| Las migraciones de Biblioteca rompen la colección real en Azure SQL | La validación local con SQLite y datos de demostración está hecha; se aplican primero con autorización y credenciales del propietario, antes de conciliar la colección real; SQLite y SQL Server generan scripts desde el mismo modelo |
| La migración a Tengo y Leído pierde posesiones o inventa lecturas | `Tengo = true` y `Leido = false` por defecto, cuarentena intacta, ensayo con copia local y después en Azure SQL con copia verificada tras conciliar; no se infiere ninguna lectura |
| Queda una vía de alta libre en la API o en la portada | Se retiran las rutas de series y tomos de colección y sus pruebas en el mismo lote que el nuevo contrato; la cuenta solo asocia fichas y el Catálogo solo lo administra el propietario |
| `Leído` y `Tengo` se acoplan y no se puede leer sin tener | Dos booleanos independientes con pruebas de las cuatro combinaciones y de quitar una marca sin tocar la otra |
