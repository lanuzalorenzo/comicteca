# El plan: de mi portátil a internet

Cuatro fases, como montar una tienda: primero el género, luego el local, después el cartel y al final abrir la puerta a alguien más. Cada fase tiene una condición que se ve a simple vista; si no se cumple, no paso a la siguiente.

## Fase 1 — Que funcione en mi casa (cerrada el 3 de noviembre de 2026)

**Se cierra cuando** la colección se carga desde el CSV y puedo buscar en el móvil.

- El conjunto de demostración cargado desde el CSV, en local.
- 5 pruebas en verde en el cierre y compilación sin avisos; hoy son 382 pruebas .NET (318 de la API y el dominio, 64 del contrato compartido) y 142 en el núcleo Android, además de 116 comprobaciones de interfaz web y 54 de la e2e Android en emulador.
- La lectura de la Biblioteca por API —ficha por identificador y búsqueda por EAN/ISBN, título, colección, editorial o número— está **Parcial** en la etapa 1 de los ADR 0015 y 0018: contrato y endpoints validados en local el 22 de diciembre de 2026; el caso de uso de importación y mantenimiento está implementado y probado en local con SQLite temporal, pero no se expone en API ni en pantallas; faltan las pantallas de consulta en web y Android y la exposición del mantenimiento.
- El alta de tomo solo con ficha de Biblioteca existente está **Parcial**: dominio, Application y API validados en local el 22 de diciembre de 2026 con rechazo estricto de campos ajenos, 409 para ficha o EAN derivado duplicado y baja que conserva la ficha; faltan la interfaz de alta desde la Biblioteca en web y Android.
- La conciliación de la colección con la Biblioteca está **Parcial**: caso de uso, lector CSV, cuarentena de solo lectura y endpoints `POST /api/conciliacion` y `GET /api/cuarentena` validados en local el 22 de diciembre de 2026 con SQLite temporal y el CSV de demostración; resuelve por EAN/ISBN o por título, editorial y número, enlaza las confirmadas, conserva las no resueltas en cuarentena con su código y la marca «sin conciliar», retira la entrada obsoleta si se resuelve más tarde, no crea fichas de Biblioteca y es idempotente; la pantalla de cuarentena está **Validado** en web en local con la e2e del 22 de diciembre de 2026 y **Parcial** en Android (cliente y ViewModel probados con 142 pruebas del núcleo y la pantalla recorrida con sesión en la e2e del emulador el 22 de diciembre de 2026 contra el emisor de prueba; faltan el login con la cuenta real y la prueba en un móvil físico); faltan la interfaz para lanzar la conciliación, aplicar las migraciones en Azure SQL y conciliar la colección real.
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
- La publicación de la web la desencadena cada fusión en `main`, por decisión mía; el despliegue de la API se añade al mismo flujo con la imagen firmada y está pendiente de su primer run (**Parcial**). Crear recursos nuevos o cambiar la infraestructura sigue exigiendo mi autorización explícita.

La decisión y sus números están en el [ADR 0003](adr/0003-hospedaje-de-la-api.md).

## Fase 3 — Que me avise (Diseño)

**Se cierra cuando** una ejecución diaria encuentra un tomo nuevo de una serie que sigo y me lo dice.

- Leo las novedades de Norma, Planeta, Ivrea y Panini, que son la mayoría de mi colección.
- Dos reglas: un número mayor que el último que tengo es novedad; un salto de dos o más es un hueco.
- Ejecución programada en Functions, con un timer trigger (disparador por tiempo) separado de la API, que no duplique avisos y que deje registro de la última vez que salió bien.
- Resumen por correo o Telegram.

## Fase 4 — Compartirla (Pendiente)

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
