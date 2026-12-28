# Modelo de amenaza de Comicteca

Una casa no se protege cambiando la cerradura: se protege sabiendo por dónde se entra. Esta página hace eso con la API: recorre cada puerta, dice qué podría pasar por ella y qué control la cierra. No es un inventario de herramientas, sino la lista de lo que hoy frena un ataque, lo que solo está diseñado y lo que sigue abierto.

**Última revisión:** 28 de diciembre de 2026.
**Alcance:** la API (`/health`, `/api/mi-coleccion`, `/api/mi-coleccion/{obraId}`, `/api/catalogo/por-codigo/{codigo}`, `/api/cuenta/fichas/{id}/estado`, `/api/biblioteca/fichas`, `/api/biblioteca/fichas/{id}`, `/api/biblioteca/importacion`, `/api/conciliacion`, `/api/cuarentena` y `/api/auditoria`), la web que la consume —incluido el lector de códigos con cámara—, el cliente Android, la pila Docker local con SQLite y el código preparado de producción (SQL Server, Entra ID, Azure y publicación manual) **sin desplegar**. La red doméstica, el navegador, el sistema operativo anfitrión y la copia fuera del equipo quedan fuera del código.

## 1. Puertas de entrada

La API tiene trece rutas de negocio más `/health`. Todas exigen `Authorization: Bearer` salvo `/health`, que es anónimo y no devuelve datos. No existe interruptor, modo desarrollo ni bandera que desactive la autenticación (ADR 0006). El modo se elige con `Autenticacion:Modo`: sin valor o `Local` (por defecto) usa la clave local; `EntraId` valida JWT de Entra ID. Un modo desconocido o la falta de configuración del modo elegido detiene el arranque (ADR 0023). Las rutas antiguas de series, tomos y búsqueda de tomos por código están retiradas y responden 404 con sesión.

- **Modo `Local`:** exige `Autenticacion:TokenLocal`, compara su SHA-256 en tiempo constante y emite la cuenta fija `propietario`.
- **Modo `EntraId`:** exige `Authority`, `Audience` y `CuentaPermitida`. Valida firma, emisor, audiencia, caducidad y `oid` permitido; si se configura `ClientesPermitidos`, exige que `azp` esté en la lista. La clave antigua `ClientePermitido` se rechaza para no dejar una puerta ambigua. La API no acepta la clave local en este modo.

| Método | Ruta | Qué hace | Datos que toca |
|---|---|---|---|
| `GET` | `/health` | Responde que el servicio vive | Ninguno |
| `GET` | `/api/mi-coleccion` | Devuelve una página filtrada de grupos por obra y editorial con los estados de la cuenta y totales globales | Lectura acotada a una página de hasta 100 grupos |
| `GET` | `/api/mi-coleccion/{obraId}` | Devuelve las fichas de esa obra y editorial con sus estados, o 404 | Lectura de una obra y sus fichas; 400 si falta `editorial` |
| `GET` | `/api/catalogo/por-codigo/{codigo}` | Busca una ficha por EAN/ISBN normalizado y devuelve su estado en la cuenta | Lectura de una ficha y de la asociación; 400/404 |
| `PUT` | `/api/cuenta/fichas/{id}/estado` | Fija `{tengo, leido}`: crea, cambia o, con `false/false`, borra la asociación | Escritura de `AsociacionCuenta` y auditoría |
| `GET` | `/api/biblioteca/fichas` | Busca fichas por código, título, colección, editorial o número | Lectura paginada de hasta 100 fichas |
| `GET` | `/api/biblioteca/fichas/{id}` | Devuelve una ficha del Catálogo, o 404 | Lectura de una ficha |
| `POST` | `/api/biblioteca/fichas` | Crea una ficha del Catálogo | Escritura de ficha, obra o colección si no existen, y auditoría |
| `PUT` | `/api/biblioteca/fichas/{id}` | Corrige una ficha y el código de los tomos heredados enlazados | Escritura de ficha, tomos heredados y auditoría en transacción |
| `DELETE` | `/api/biblioteca/fichas/{id}` | Borra una ficha y sus asociaciones; 409 si un `Tomo` heredado la referencia | Escritura de ficha, asociaciones y auditoría |
| `POST` | `/api/biblioteca/importacion` | Importa fichas desde CSV o JSON de forma atómica | Escritura de fichas; si algo falla no escribe nada |
| `POST` | `/api/conciliacion` | Concilia una colección heredada contra el Catálogo y manda lo no resuelto a cuarentena | Lectura y enlace de tomos heredados, escritura de cuarentena y auditoría |
| `GET` | `/api/cuarentena` | Lista filas sin conciliar en solo lectura | Lectura de la cuarentena |
| `GET` | `/api/auditoria` | Devuelve las últimas escrituras auditadas | Lectura acotada del registro de auditoría |

## 2. Qué controla cada amenaza

| Amenaza | Control actual | Límite o hueco |
|---|---|---|
| Lectura o escritura sin sesión | Política de autorización por defecto con la cuenta de la sesión; `/health` es la única ruta anónima | — |
| Fuerza bruta contra la clave local | Clave larga y aleatoria fuera de Git; comparación en tiempo constante; límite de 120 peticiones por minuto e IP; el límite se puede bajar con `Limites:PermitLimit` | Solo aplica al modo `Local`; el límite no está calibrado con carga y un ataque distribuido lo esquiva; la clave no tiene rotación automática |
| Suplantación de la cuenta local | Una sola cuenta fija; la clave no se guarda en el servidor, solo su huella SHA-256 en memoria | Quien obtiene la clave actúa como propietario hasta que se cambie en `.env` |
| Token de Entra ID falso, caducado, de otro emisor o de otra audiencia | Validación de firma, emisor, audiencia y vigencia; `oid` debe ser la cuenta permitida; los errores devuelven 401 o 403 sin detalle | La prueba es con emisor OIDC local, no con un tenant real; la revocación de un token vivo depende de su caducidad |
| Token válido de otra cuenta o de otro cliente del tenant | `CuentaPermitida` se compara con `oid`; si `ClientesPermitidos` está configurado, `azp` debe estar en la lista; la clave local no vale en modo `EntraId` | Si no se configura `ClientesPermitidos`, la puerta queda cerrada por `oid` pero no por cliente; el despliegue real debe fijar ambos registros |
| Configuración de identidad ausente, incompleta o ambigua | La API y la web fallan al arrancar o muestran configuración ausente; la app muestra `PantallaSinConfiguracionPage`; modo desconocido y `ClientePermitido` heredado se rechazan; la autenticación no se puede desactivar | Sin tenant real no se ha recorrido el flujo completo de consentimiento, cierre y renovación de MSAL en web y Android |
| Robo de la clave o del token en el navegador | En `Local`, `comicteca.clave` vive en `localStorage`; en `EntraId`, MSAL guarda el token en `sessionStorage` y la web exige `Authority` HTTPS absoluta salvo direcciones locales de prueba; la CSP bloquea scripts externos y `frame-ancestors 'self'` evita clickjacking | Un XSS en la propia web o el acceso físico al navegador permiten leer la credencial; `localStorage` no se borra al cerrar la pestaña; cerrar sesión en local no revoca la clave en la API |
| Robo de la credencial en Android | `SecureStorage`; `allowBackup=false`; `FLAG_SECURE`; sin copia ni transferencia; al cambiar de modo se limpian las claves del otro; renovación silenciosa dos minutos antes de caducar; cierre de sesión limpia el almacén aunque MSAL falle | No se ha probado en un móvil físico ni con MSAL real |
| Tráfico interceptado en la red de casa | La pila local sirve HTTP en LAN; en `EntraId` la web exige HTTPS para la autoridad salvo el emisor local de prueba y Android exige HTTPS para la API salvo loopback/`10.0.2.2`; el perfil TLS de producción está preparado | **Abierto en local:** no hay TLS en la pila diaria; en `Local` la clave viaja en cada petición y en `EntraId` el token, si se sirve por LAN sin TLS. Android permite tráfico en claro en toda la app (`network_security_config.xml`) porque la dirección de la API local es configurable y usa HTTP en la red de casa; aceptado solo mientras la red sea de confianza. El perfil TLS no está desplegado |
| CSRF desde otra web | La API exige cabecera `Authorization`, no cookies, y CORS niega orígenes no declarados | El CORS solo limita navegadores; un cliente HTTP fuera del navegador no está sujeto a CORS |
| Cuerpo enorme o muchos campos | Tope global y por ruta; 1 MB también en importación; validación estricta de contratos y rechazo de campos extra | — |
| Rutas antiguas de alta libre | Retiradas en el mismo lote que el contrato nuevo; responden 404 con sesión y hay pruebas de que la cuenta no crea fichas | Las tablas heredadas `Series`/`Tomos` siguen en la base para conciliación |
| Inyección o corrupción de datos | EF Core parametriza; validación en dominio y API; importación y edición atómicas; claves únicas normalizadas | SQLite no está pensado para varios escritores simultáneos; no hay pruebas de concurrencia real entre peticiones |
| Inflado de respuestas o enumeración | Paginación con máximo 100; códigos y fichas inexistentes devuelven 404; errores de validación sin detalles internos | El listado de cuarentena y auditoría no está paginado más allá del límite de lectura |
| Repudio de escrituras | Interceptor de auditoría con cuenta, acción y entidad en la misma transacción de la escritura; rutas de lectura separadas | La base local no separa roles de base de datos: quien escribe el archivo puede borrar la auditoría |
| Pérdida de datos | Copia consistente con la API de respaldo de SQLite, archivo `0600` en carpeta `0700`, restauración probada en volumen limpio con huellas por tabla | La copia no es automática ni cifrada en reposo; depende de lanzar el script; no hay copia probada de SQL Server |
| Fuga por repositorio o CI | `.env`, `.datos/`, bases, `appsettings` locales y `Android.props` ignorados; Gitleaks sobre el historial; sin credenciales en compose; secreto de BuildKit para el feed NuGet; valores de tenant solo por entorno o configuración local | La colección real no debe copiarse nunca al árbol ni a un commit; un valor de sesión pegado por error en un archivo versionado solo lo frena la revisión y Gitleaks |
| Configuración de producción o Azure mal desplegada | `compose.prod.yaml`, `compose.imagen.yaml` y Bicep fijan `Autenticacion__Modo=EntraId`; validación de valores de sesión y `ExigirSesion` en CI; workflows solo manuales sobre `main` con entornos `api`/`swa`; el CI compila Bicep sin avisos y escanea IaC e imágenes | **Sin desplegar:** no hay recursos, tenant ni entornos de GitHub configurados; la primera ejecución real de los workflows no está probada |
| SQL Server preparado | `Datos:Proveedor=SqlServer` exige cadena de datos con credencial o identidad gestionada, cadena de migraciones separada obligatoria, `Encrypt=Strict`, `TrustServerCertificate=false` y agrupación desactivada; el modelo y sus migraciones se validan sin servidor; `scripts/comicteca-bd` valida en local con un contenedor SQL Server 2025 desechable las dos identidades y las denegaciones | El ensayo es manual y no está en CI; Azure SQL no está desplegado y no hay copia/restauración de SQL Server probada; la API lleva la identidad de migraciones mientras migra y el usuario del servicio no tiene DDL (riesgo residual aceptado) |
| Cámara y código | El escaneo ocurre en el dispositivo; la API no recibe vídeo ni fotogramas; la búsqueda solo confirma o busca, nunca crea; entrada manual disponible | En web, HTTP por LAN no habilita `getUserMedia` salvo en localhost; falta probar en móvil real |
| Dependencias e imágenes | Versiones fijadas, Dependabot con auto-merge de parche y minor, CodeQL, auditoría NuGet, Trivy sobre las dos imágenes y sobre `infra/main.json`, usuario no root en ambos contenedores | Las imágenes base se actualizan al construir; no hay publicación automática |
| Exposición fuera de casa | La pila local no abre puertos fuera de la red doméstica ni publica sitios o imágenes; no hay túnel, proxy público ni dominio; los workflows de publicación son manuales | El puerto de la API en LAN es alcanzable por cualquier dispositivo de la red; la clave local o el token son la única barrera y no hay TLS en la pila diaria |

## 3. Superficie de datos

- La base SQLite del volumen `comicteca_datos` contiene el Catálogo, las asociaciones, la cuarentena y la auditoría. No guarda fechas de compra o lectura, datos de pago, contactos ni identificadores de terceros. En modo `EntraId` la auditoría registra el `oid` de la cuenta permitida como `CuentaId`.
- El CSV real se monta en solo lectura en `/import/coleccion.csv` y nada más arrancar se lee; la imagen contiene solo el CSV inventado de demostración.
- La copia de seguridad es un archivo SQLite autocontenido; no incluye la clave local ni el `.env`. Quien tenga el archivo lee la colección.
- `.env` contiene la clave local y el token de solo lectura de GitHub Packages; ambos viven fuera de Git con permisos restrictivos.
- Los valores de Entra ID y de Azure —autoridad, audiencia, cuenta permitida, client IDs, secretos de federación— no se versionan; viven en GitHub Environments, variables del host o archivos locales ignorados.

## 4. Lo que queda abierto

1. **TLS en LAN local:** sin HTTPS en la pila diaria, la clave local y las respuestas viajan en claro dentro de la red doméstica. Se acepta mientras el uso sea solo en casa y la red sea de confianza; si se abre a más dispositivos o redes, hace falta TLS. El perfil de producción con TLS está preparado y no desplegado.
2. **Entra ID sin tenant real:** el modo `EntraId` se validó con pruebas de contrato y con un emisor OIDC local de HTTPS efímero. Faltan los registros reales, el consentimiento, el cierre de sesión y la renovación con MSAL en web y Android.
3. **Azure sin desplegar:** no hay recursos, presupuesto, tenant ni entornos `api`/`swa` configurados. Bicep, los scripts y los workflows solo tienen validación estática; la primera ejecución manual no está probada.
4. **SQL Server solo validado en local:** el proveedor, la cadena de migraciones y la configuración se validan en local, y `scripts/comicteca-bd` prueba la integración en un contenedor SQL Server 2025 desechable; el ensayo no está en CI y no hay Azure SQL desplegado ni copia/restauración de SQL Server probada.
5. **Android parcial:** faltan la compilación del APK en este equipo por falta de SDK, la e2e en emulador, el móvil físico, la tableta, la cámara real y el flujo MSAL real.
6. **Cámara web en HTTP:** `getUserMedia` exige contexto seguro; fuera de `localhost` el escáner de la web no está disponible. La alternativa es Android o entrada manual.
7. **Clave local única sin rotación ni roles:** cambiar la clave invalida todas las sesiones, pero no hay caducidad ni permisos diferenciados. En `EntraId` hay una sola cuenta permitida y no hay permisos por rol.
8. **Copia manual:** el script de copia existe y se ha probado, pero no hay temporizador que lo ejecute ni alerta si falla.
9. **Auditoría en el mismo archivo:** sin roles de base de datos, la auditoría no es a prueba de un atacante con acceso de escritura al archivo.
10. **Cobertura y dispositivos reales:** faltan pruebas en móvil físico, cámara real y lector de pantalla; la interfaz de Blazor se cubre con e2e en Chromium.
11. **Tablas heredadas:** `Series` y `Tomos` siguen en el esquema para migración y conciliación; su retirada física está pendiente.

## 5. Cómo se mantiene

- Cada ruta nueva o cada control que cambie actualiza esta tabla y `docs/capacidades.md` en el mismo lote.
- Un estado sube solo con la prueba que lo sostiene; un diseño no es una validación.
- La página es publicable: no lleva direcciones reales, identificadores de cuenta ni datos de la colección.
