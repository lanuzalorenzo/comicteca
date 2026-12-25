# 30 de noviembre de 2026 — Lectura por identificador, cliente autorizado y diagnóstico

Entrada ligada a [`docs/capacidades.md`](../docs/capacidades.md), al [modelo de amenaza](../docs/modelo-de-amenaza.md) y al [procedimiento de pruebas](../docs/pruebas.md). El motivo de cada cambio va en el commit; aquí queda lo que se midió en local y lo que observó el CI.

## Resultado observado

- La ficha de una serie descargaba la colección entera y filtraba en el navegador. Con la instancia desplegada eso es una lectura completa por cada detalle. Ahora la API expone `GET /api/series/{id}`, que devuelve la serie con sus tomos o un 404, y el alta responde con `Location` apuntando a esa ruta. La web y el núcleo Android leen por identificador.
- La API solo comprobaba la cuenta (`oid`). Cualquier otra aplicación del mismo tenant a la que se le concediera el scope podía pedir un token válido. Se añadió `Autenticacion:ClientePermitido`, que compara la claim `azp`; es opcional para no romper un despliegue anterior y recomendado en cuanto el registro de la web está fijado.
- La web no tenía diagnóstico ni aviso de privacidad accesibles. Se añadieron dos páginas —version, API, estado de `/health`, latencia, cuenta con sesión y caducidad del token, sin leer datos de la colección, y el aviso mínimo— enlazadas desde el menú de la cuenta y la entrada anterior a la sesión. No se toca el pie de la identidad, que va por huellas.
- Las lecturas idempotentes reintentaban solo en Android. El reintento de un `GET` ante un 5xx o un fallo de red pasa al contrato compartido (`ReintentoDeLectura`) y la web lo encadena tras el portador del token. El núcleo Android conserva además su tubería de Polly: es una diferencia de plataforma anotada.
- La e2e añade que el token de la API no queda en `localStorage` y vive en la sesión de la pestaña. Lo observó el CI del PR #75 con el emisor de prueba ([run 46440689937](https://github.com/lanuzalorenzo/comicteca/actions/runs/46440689937), `headSha` `0f524a5`, trabajo «Interfaz en navegador (375 px)» en verde); no se ha corrido en esta sesión.

## Evidencia en local

- `dotnet build Comicteca.slnx -c Release` sin avisos y `dotnet test` de la solución en verde: **135 pruebas** (104 de API y dominio, 31 del contrato compartido). `tests/Comicteca.App.Tests`, fuera de la solución, en **133**: las dos nuevas cubren que un `POST` no se reintenta ante un fallo de red y que un `GET` con 5xx se intenta tres veces.
- `dotnet format Comicteca.slnx --verify-no-changes` sin cambios y `gitleaks detect` sin hallazgos.
- El proyecto nuevo `tests/Comicteca.Client.Tests` cubre formato, filtro, validación, errores de ProblemDetails y el reintento de lectura: **94,8 % de línea** sobre `Comicteca.Client`, sin el contexto de serialización generado. El CI mide el umbral del 80 % en un paso propio.
- Pruebas nuevas o ampliadas: lectura por identificador con 200 y 404, `Location` en el alta, token sin `azp` y con otro cliente con 403, y el arranque sin el cliente opcional.

## Qué queda pendiente

- Fijar `Autenticacion__ClientesPermitidos__0` y `Autenticacion__ClientesPermitidos__1` en el despliegue (sustituyen a `Autenticacion__ClientePermitido` desde el 25 de diciembre de 2026) y comprobar el 403 con un token de otro cliente contra el tenant real. Mientras no se fije, el control está en el código y probado en local, no en la instancia.
- Renovar la revisión de Container Apps con la imagen firmada: el procedimiento está en [`infra/README.md`](../infra/README.md) y su estado es **Runbook preparado**. Cambiar un recurso de Azure exige autorización explícita.
- El login con la cuenta real en Android y la prueba en un móvil físico siguen sin hacer: el cliente está en **Parcial**.
- El paginado de servidor no está en ninguno de los dos clientes; la colección actual cabe en una lectura y el cambio de contrato se decide antes de implementarlo.

## Límites

- El diagnóstico de la web no tiene prueba de interfaz propia; se sostiene en que compila y en la e2e de sesión. Su estado es **Parcial**.
- El cierre no convierte en Validado nada que dependa de credenciales del propietario, de un teléfono o de un recurso de Azure.
