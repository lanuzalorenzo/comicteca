# Modelo de amenaza de la Comicteca

Una casa no se protege cambiando la cerradura: se protege sabiendo por dónde se entra. Esta página hace eso con la API: recorre cada puerta, dice qué podría pasar por ella y qué control la cierra. No es un inventario de herramientas, sino la lista de lo que hoy frena un ataque, lo que solo está diseñado y lo que sigue abierto.

**Última revisión:** 25 de diciembre de 2026.
**Alcance:** la API (`/health`, `/api/series`, `/api/tomos/por-codigo/{codigo}`, `/api/biblioteca/fichas`, `/api/biblioteca/fichas/{id}`, `/api/conciliacion`, `/api/cuarentena` y `/api/auditoria`), la web que la consume y la base de datos local y de Azure SQL. Quedan fuera la cuenta de Azure, la suscripción y el pipeline de despliegue: no se protegen desde el código.

## 1. Puertas de entrada

La API tiene trece rutas. Todas exigen un token de Entra ID de la cuenta permitida salvo `/health`, que es anónimo y no devuelve datos. La API no arranca sin emisor, audiencia y cuenta en ningún entorno: no hay interruptor que la deje abierta (ADR 0006), y `compose` se niega a arrancar sin esos valores. La barrera es la autenticación; el loopback solo acota el ensayo local.

| Método | Ruta | Qué hace | Datos que toca |
|---|---|---|---|
| `GET` | `/health` | Responde que el servicio vive | Ninguno |
| `GET` | `/api/series` | Devuelve una página filtrada por texto y editorial, con totales y editoriales | Lectura acotada a una página de hasta 100 series |
| `GET` | `/api/series/{id}` | Devuelve una serie con sus tomos, o 404 | Lectura de una serie |
| `GET` | `/api/tomos/por-codigo/{codigo}` | Busca un tomo de la colección por EAN/ISBN normalizado, con 400/404 | Lectura de un tomo y su serie |
| `GET` | `/api/biblioteca/fichas` | Busca fichas de la Biblioteca por código normalizado, título, colección, editorial o número | Lectura acotada a una página de hasta 100 fichas |
| `GET` | `/api/biblioteca/fichas/{id}` | Devuelve una ficha de Biblioteca, o 404 | Lectura de una ficha |
| `POST` | `/api/conciliacion` | Concilia filas heredadas y, si se envía, un CSV con la Biblioteca; enlaza las confirmadas y conserva las no resueltas en cuarentena | Escritura de enlaces de colección y filas de cuarentena; lectura de la Biblioteca; nunca crea ni modifica fichas |
| `GET` | `/api/cuarentena` | Devuelve las filas en cuarentena marcadas «sin conciliar» | Lectura en solo lectura de la cuarentena |
| `POST` | `/api/series` | Da de alta una serie | Escritura |
| `DELETE` | `/api/series/{id}` | Da de baja una serie | Escritura |
| `POST` | `/api/series/{id}/tomos` | Añade un tomo | Escritura |
| `DELETE` | `/api/series/{id}/tomos/{tomoId}` | Quita un tomo | Escritura |
| `GET` | `/api/auditoria` | Devuelve las últimas escrituras con su fecha y su cuenta | Lectura del rastro |

Las rutas de Biblioteca son de solo lectura: devuelven DTOs sin campos editables ni de posesión, no crean ni modifican fichas y leen sin seguimiento. La búsqueda acota el tamaño de página a 100 y valida el código con la misma normalización del contrato compartido. El alta de un tomo solo declara `fichaBibliotecaId`; rechaza con 400 cualquier campo ajeno, exige que la ficha exista y devuelve 409 si la ficha o su EAN derivado ya están vinculados a otro tomo; la baja del tomo solo quita la posesión y conserva la ficha.

La conciliación y la cuarentena comparten la autenticación del resto de la API; el límite general de 16 KB por cuerpo se eleva a 1 MB solo en `POST /api/conciliacion` para que quepa el CSV completo. `POST /api/conciliacion` acepta solo un cuerpo vacío, un objeto JSON con `csv` —la clave se reconoce sin distinguir mayúsculas, no puede repetirse y cualquier campo extra da 400 en `errors.campos`— o un CSV crudo declarado como `text/csv` o `text/plain`, con cabecera `Serie,Editorial,Numero,Edicion` y quinta columna opcional `Codigo` (o sus alias `CodigoEan` e `Isbn`), y valida cabecera, filas, longitudes, número y código antes de escribir; un lote inválido responde 400 y no toca la base. En una única transacción resuelve por EAN/ISBN y por título, editorial y número, enlaza las coincidencias únicas, conserva las no resueltas en `Cuarentena` con su código EAN/ISBN cuando lo trae, deduplicadas por serie, editorial, número, edición y código y sin crear fichas de Biblioteca, y retira la entrada obsoleta cuando una fila se resuelve más tarde sin borrar las pendientes; repetir la operación es idempotente. `GET /api/cuarentena` devuelve DTOs de solo lectura con el código y la marca fija «sin conciliar» y no expone escritura. La pantalla web `/cuarentena` y la pantalla Android de cuarentena consumen ese endpoint en solo lectura, sin acciones de editar, borrar, crear ni enlazar y sin mezclar sus filas con la colección ni la Biblioteca.

La web es un cliente Blazor WebAssembly: no guarda la contraseña y no firma peticiones; pide el token a Entra ID y lo pone en la cabecera. El 12 de noviembre de 2026 se probó contra el tenant real: la web lista con la cuenta permitida y la API rechaza sin token y con una cuenta no permitida. El alta y la baja desde la interfaz y el cierre de sesión que vuelve al inicio se validaron con el emisor de prueba el 14 y el 22 de noviembre de 2026; contra el tenant real, el alta y la baja quedaron probadas el 29 de noviembre de 2026 desde la web publicada.

## 2. STRIDE

| Familia | Escenario concreto | Control | Estado |
|---|---|---|---|
| Suplantación | Alguien se hace pasar por el propietario y llama a la API | Inicio de sesión con Entra ID y validación de firma, emisor, audiencia y vigencia; la cuenta `oid` y, si se configura, la lista de clientes `azp` (Web y Android) | Parcial: validado con emisor de prueba y contra el tenant real el 12 de noviembre de 2026; el alta y la baja se validaron en el e2e el 14 de noviembre de 2026 y el cierre de sesión el 22; contra el tenant real el alta quedó probada el 29 de noviembre de 2026. La comprobación de `azp` se añadió el 30 de noviembre de 2026, se convirtió en lista Web + Android el 25 de diciembre de 2026 y se prueba en local; falta fijar la lista en el despliegue |
| Manipulación | Añadir, borrar o conciliar series y tomos sin permiso | La misma autenticación y una sola cuenta permitida; consultas parametrizadas por EF Core | Validado en local la primera; Parcial la segunda |
| Repudio | Borrar una serie y no poder decir quién ni cuándo | Registro de altas y bajas con fecha y origen | Validado en local el 18 de noviembre de 2026: cada escritura deja una fila con la fecha, la operación y el `oid` del token, en la misma transacción ([ADR 0011](adr/0011-auditoria-y-respaldo.md)); en Azure SQL, validado el 28 de noviembre de 2026 con el `DENY` sobre `Auditoria`; la copia automática se restauró y se comprobó el 29 de noviembre de 2026 |
| Divulgación | Leer la colección desde cualquier cliente que tenga la dirección | Autenticación y HTTPS en el despliegue | Parcial: autenticación probada contra el tenant real el 12 de noviembre de 2026; HTTPS validado en el perfil de producción el 15 de noviembre de 2026 (B.2). El servidor SQL acepta servicios de Azure (`0.0.0.0`), no solo los recursos del propietario; lo acotan Entra ID obligatorio y la ausencia de contraseñas, y no tiene reglas de servidor fuera de la plantilla |
| Denegación | Ráfagas de peticiones o cuerpos enormes | Límite por IP y tamaño máximo de cuerpo | Validado en local el 9 de noviembre de 2026: 429 y 413; en el perfil con proxy el cubo del límite es compartido |
| Elevación | El usuario de la aplicación puede crear tablas en la base | Usuario sin DDL; las migraciones con otro usuario | Validado en el ensayo con SQL Server en contenedor (16 de noviembre de 2026); en Azure SQL, validado el 28 de noviembre de 2026 con dos identidades |

## 3. OWASP API Security Top 10 (2023)

| Categoría | Aquí | Estado |
|---|---|---|
| API1 BOLA | No aplica: una cuenta y una colección; no hay objetos de otros usuarios que alcanzar | Validado (excepción revisada) |
| API2 Autenticación rota | Aplica: toda ruta salvo `/health` exige token y la cuenta permitida | Parcial: probado contra el tenant real el 12 de noviembre de 2026 —401 sin token, 403 con otra cuenta, 200 con la permitida—; el alta y la baja se validaron en el e2e el 14 de noviembre de 2026 y el cierre de sesión el 22; contra el tenant real el alta quedó probada el 29 de noviembre de 2026 |
| API3 Autorización de propiedades | Los contratos de entrada solo declaran los campos que se aceptan; el identificador no se asigna desde el cuerpo | Validado en local el 22 de diciembre de 2026: en el alta de serie un `id` ajeno y campos fuera del contrato se ignoran y el identificador lo genera el servidor; en el alta de tomo el cuerpo solo admite `fichaBibliotecaId`, cualquier campo ajeno se rechaza con 400 en `errors.campos`, la ficha o el EAN derivado duplicados dan 409, los campos de catálogo se leen de la ficha y la baja de tomo conserva la ficha; en la conciliación solo se admite `csv` en JSON o un CSV crudo, cualquier campo extra da 400 en `errors.campos` y las filas se validan antes de escribir |
| API4 Consumo sin límite | Aplica: cuota de 120 peticiones por minuto y cuerpo máximo de 16 KB, con 1 MB solo en `POST /api/conciliacion` | Validado en local el 9 de noviembre de 2026; el límite de conciliación se amplió y probó el 22 de diciembre de 2026; detrás del proxy el cubo es compartido |
| API5 BFLA | No aplica: un solo rol, sin operaciones privilegiadas | Validado (excepción revisada) |
| API6 Flujos sensibles | Altas masivas automatizadas contra la colección | Pendiente; lo cubre el límite |
| API7 SSRF | No aplica: la API no llama a direcciones que reciba del cliente | Validado (no aplica) |
| API8 Configuración insegura | CORS con lista, cabeceras de seguridad, HTTPS con HSTS en el perfil de producción y OpenAPI solo en desarrollo | Parcial: transporte validado en local el 15 de noviembre de 2026; falta en el despliegue |
| API9 Inventario | Solo las rutas de la sección 1; el documento OpenAPI se publica únicamente en desarrollo | Validado: revisión del código |
| API10 Consumo de APIs ajenas | No aplica: solo lee un CSV local y su propia base | Validado (no aplica) |

BOLA y BFLA quedan fuera por diseño, no por olvido: mientras haya una sola cuenta no existe «un objeto de otro». Si algún día hay varias cuentas, la excepción se retira y la autorización pasa a ser por propietario.

## 4. Lo que ya frena algo

Los estados de estos controles, con su prueba, están en [capacidades.md](capacidades.md). Aquí solo importa qué frena cada uno y el límite que hay que recordar.

| Control | Dónde | Límite |
|---|---|---|
| CORS con lista de orígenes y denegación por defecto | `src/Comicteca.Api/appsettings.Development.json`, `Program.cs`, `LL.Security` | Prueba automática del origen permitido y del denegado; solo limita navegadores |
| OpenAPI solo en Development | `Program.cs` | En desarrollo se publica el documento; en producción no |
| Consultas parametrizadas por EF Core | `Infrastructure` | Las pone el marco; sin prueba de inyección |
| Contenedores de la API y la web sin usuario privilegiado | `src/Comicteca.Api/Dockerfile`, `src/Comicteca.Web/Dockerfile` | Dos: la API con `APP_UID` y la web con `nginx` en el puerto 8080; el CI comprueba que la web no arranca con `id -u` 0 |
| Puertos atados a loopback | `compose.yaml` | Solo en local; el despliegue cambia la barrera |
| Sin secretos en el historial | `.gitleaks.toml`, CI | Cubre el historial alcanzable; no un clon ya hecho |
| Sin secretos en lo que se sirve al navegador | `scripts/comprobar-web-publicada.sh`, CI | Los dos `appsettings` publicados solo llevan claves del registro y `wwwroot` no trae llaves por cabecera ni por extensión; no audita el contenido de las librerías de terceros ni un archivo suelto con otro nombre |
| Dependencias auditadas | CI | NuGet y npm; no cubre la imagen |
| Entrada acotada por contratos | `Api/Contratos.cs`, `ConsultaDeSeries` | Prueba negativa en `EscrituraApiTests`: en el alta de serie un `id` o un campo fuera del contrato se ignoran; en el alta de tomo solo se admite `fichaBibliotecaId` y cualquier campo ajeno —incluidos `id`, número, edición, título, editorial y código— devuelve 400 en `errors.campos`; una ficha ausente o vacía da 400, una ficha o serie inexistente 404 y una ficha o EAN derivado duplicados 409; en la conciliación solo se admite `csv` —sin distinguir mayúsculas y sin claves repetidas— o un CSV crudo, se rechazan campos extra y filas inválidas con 400 y nada se escribe si el lote falla. En el listado, página mínima 1, tamaño entre 1 y 100 (24 por defecto) y filtros recortados; el texto y la editorial se enlazan como parámetros de EF Core |

## 5. Controles previstos

| Control | Amenaza que cubre | Qué lo demostrará | Estado |
|---|---|---|---|
| Inicio de sesión con Entra ID, una sola cuenta | Suplantación, manipulación, divulgación | Sin token, 401; con token de otra cuenta, 403; con token de otro cliente, 403; los clientes Web y Android de la lista leen; la suite de contrato sigue en verde | Parcial: validado con emisor de prueba y probado contra el tenant real el 12 de noviembre de 2026 —401 sin token, 403 con otra cuenta, 200 con la permitida—; el alta y la baja se validaron en el e2e el 14 de noviembre de 2026 y contra el tenant real el alta quedó probada el 29 de noviembre de 2026. El `azp` tiene prueba de contrato desde el 30 de noviembre de 2026 y la lista Web + Android desde el 25 de diciembre de 2026 |
| Cabeceras, CSP, HTTPS y HSTS | Divulgación, configuración insegura | Cabeceras en respuesta normal y en error, con prueba automática en los contenedores; CSP de la web con Blazor cargando y el nonce comprobado; con TLS, HSTS en las tres respuestas y el HTTP redirigido | Validado en local, también sobre el perfil HTTPS el 15 de noviembre de 2026 (46 comprobaciones); la renovación de MSAL pendiente (B.2b) |
| Token de sesión en el navegador | Robo de sesión: un XSS en la propia web lee el almacenamiento | Prueba de que el cierre de sesión vacía la caché de MSAL y de que la CSP sigue sin `unsafe-inline`; la renovación silenciosa (B.2b) | **Validado en la caché al cerrar sesión el 22 de noviembre de 2026** ([run 45014875879](https://github.com/lanuzalorenzo/comicteca/actions/runs/45014875879)): con sesión MSAL deja el token de la API en el almacenamiento y ese token responde 200; tras cerrar sesión la web vuelve a pedir entrar y no queda ningún JWT ni en `localStorage` ni en `sessionStorage`. El 30 de noviembre de 2026 la e2e del PR #75 añade la comprobación de que el token de la API no cae en `localStorage` y el CI la ejecutó ese mismo día contra el emisor de prueba ([run 46440689937](https://github.com/lanuzalorenzo/comicteca/actions/runs/46440689937), trabajo «Interfaz en navegador (375 px)» en verde). No se descarta el XSS: un token copiado **antes** del cierre sigue respondiendo 200 hasta caducar, porque la API valida el JWT y no revoca la sesión, y la CSP limita qué scripts corren sin demostrar que no haya inyección. La renovación silenciosa (B.2b) sigue pendiente. La alternativa sigue siendo un BFF con cookie y credencial propia, en [ADR 0010](adr/0010-quien-llama-y-con-que.md) y en el flujo PKCE del portfolio ([02-flujo-oauth2-pkce.md](https://github.com/lanuzalorenzo/portfolio-ciberseguridad-lorenzo/blob/main/01-seguridad-azure/docs/02-flujo-oauth2-pkce.md)) |
| Límite por IP y tamaño de cuerpo | Denegación, flujos sensibles | Ráfaga que recibe 429, 413 por cuerpo mayor de 16 KB —salvo `POST /api/conciliacion`, con 1 MB— y `X-Forwarded-For` que no abre cuota, con prueba automática y en el contenedor | Validado en local y contenedor; el límite de conciliación se amplió y probó el 22 de diciembre de 2026 |
| Usuario de base sin DDL | Elevación | La API escribe con el usuario limitado y el intento de `CREATE` falla | Validado en el ensayo local con SQL Server 2022 en contenedor el 16 de noviembre de 2026 (`scripts/comicteca-bd`): sin `ConnectionStrings:ComictecaMigraciones` la API no arranca. Queda que la API lee la cadena del migrador mientras migra al arrancar ([ADR 0009](adr/0009-dos-identidades-en-la-base.md)); el ensayo en Azure SQL se hizo el 28 de noviembre de 2026 con dos identidades |
| Registro de escrituras y copia restaurable | Repudio | Cada alta y baja deja rastro con fecha y origen; una copia se restaura | Validado en local el 18 de noviembre de 2026: tabla `Auditoria` escrita por un interceptor en la misma transacción, cuenta tomada de la claim `oid`, `GET /api/auditoria`, una copia de SQLite restaurada en una prueba y el `DENY` de la tabla comprobado en el ensayo con SQL Server ([ADR 0011](adr/0011-auditoria-y-respaldo.md)). Queda la copia programada; la copia automática de Azure SQL se restauró a un punto en el tiempo y dio el mismo recuento el 29 de noviembre de 2026 |
| Identidad gestionada y Key Vault | Divulgación, elevación | La configuración de despliegue no contiene contraseñas | Validado el 28 de noviembre de 2026: la pila arranca con identidad gestionada y sin contraseñas, y una prueba de la suite vigila los `compose`, los `.env` y los `appsettings` versionados ([ADR 0010](adr/0010-quien-llama-y-con-que.md)). Key Vault sigue fuera hasta que haya un secreto que no sustituya una identidad |
| SAST y escaneo de imagen | Configuración insegura, cadena de suministro | CodeQL y Trivy en verde en el CI | Validado: run 43246451547 en verde (12 de noviembre de 2026), con los dos SARIF publicados |

## 6. Riesgos residuales

- **Un token robado da acceso total, y no hace falta sacarlo de la máquina.** MSAL lo guarda en el almacenamiento del navegador, que cualquier XSS en la propia web puede leer; que la API valide firma, emisor, audiencia y vigencia no lo impide, solo acota hasta cuándo sirve. El segundo factor y el acceso condicional viven en Entra ID, no en esta API. La caché se vacía al salir —probado el 22 de noviembre de 2026—, así que el robo exige un XSS con la sesión abierta o un token ya copiado, que la API no revoca; se cierra del todo con un BFF.
- **El límite por IP es local.** Un ataque distribuido lo esquiva; no hay WAF ni puerta gestionada delante. En el despliegue, además, la API está detrás del ingress y no confía en `X-Forwarded-For`: el cubo de 120 peticiones por minuto es compartido por todo el ingress, no por origen. Se desplegó sin declarar el proxy: es un riesgo residual abierto.
- **El contenedor de la web ya no corre como root.** Sirve archivos estáticos como `nginx` en el puerto 8080; queda comprobarlo en el despliegue, no solo en local.
- **El proceso que migra conoce la credencial con DDL.** La separación de identidades protege del uso, no de la lectura: mientras las migraciones se apliquen al arrancar, las dos cadenas viven en la configuración de la API. Se cierra cuando el esquema lo aplique un paso aparte, con su propia credencial ([ADR 0009](adr/0009-dos-identidades-en-la-base.md)).
- **La auditoría será un registro de aplicación**, no una prueba inmutable ni firmada.
- **SQLite en local no tiene copia automática.** En Azure la copia la pone la plataforma y hay que comprobarla, no darla por hecha.
- **El umbral del límite no está calibrado** y no hay pruebas de carga.
- **La cobertura se mide en el contrato y en el núcleo Android.** `tests/Comicteca.Client.Tests` fija el umbral del 80 % de línea sobre `Comicteca.Client` (89,93 % medido en local el 21 de diciembre de 2026, sin el código generado del contexto de serialización) y el núcleo Android mantiene el 70 % en `android.yml`. La web y la app se siguen probando de extremo a extremo; la interfaz de Blazor no tiene pruebas de componente.
- **El CORS solo limita navegadores.** No autentica ni protege de otros clientes.

## 7. Cómo se mantiene

- Cada ruta nueva o cada control que cambie actualiza esta tabla y `docs/capacidades.md` en el mismo lote.
- Un estado sube solo con la prueba que lo sostiene; un diseño no es una validación.
- La página es publicable: no lleva direcciones reales, identificadores de cuenta ni datos de la colección.
