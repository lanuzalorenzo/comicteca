# Modelo de amenaza de Comicteca

Una casa no se protege cambiando la cerradura: se protege sabiendo por dónde se entra. Esta página hace eso con la API local: recorre cada puerta, dice qué podría pasar por ella y qué control la cierra. No es un inventario de herramientas, sino la lista de lo que hoy frena un ataque, lo que solo está diseñado y lo que sigue abierto.

**Última revisión:** 27 de diciembre de 2026.
**Alcance:** la API (`/health`, `/api/mi-coleccion`, `/api/mi-coleccion/{obraId}`, `/api/catalogo/por-codigo/{codigo}`, `/api/cuenta/fichas/{id}/estado`, `/api/biblioteca/fichas`, `/api/biblioteca/fichas/{id}`, `/api/biblioteca/importacion`, `/api/conciliacion`, `/api/cuarentena` y `/api/auditoria`), la web que la consume —incluido el lector de códigos con cámara—, el cliente Android, la pila Docker local y la base SQLite del volumen `comicteca_datos`. La red doméstica, el navegador, el sistema operativo anfitrión y la copia fuera del equipo quedan fuera del código.

## 1. Puertas de entrada

La API tiene trece rutas de negocio más `/health`. Todas exigen `Authorization: Bearer <clave local>` salvo `/health`, que es anónimo y no devuelve datos. La API no arranca sin `Autenticacion:TokenLocal`: no existe interruptor, modo desarrollo ni bandera que desactive la autenticación (ADR 0006). La comparación es SHA-256 en tiempo constante y la identidad resultante es siempre la cuenta fija `propietario`. Las rutas antiguas de series, tomos y búsqueda de tomos por código están retiradas y responden 404 con sesión.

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
| Lectura o escritura sin sesión | Política de autorización por defecto con la cuenta local; `/health` es la única ruta anónima | — |
| Fuerza bruta contra la clave | Clave larga y aleatoria fuera de Git; comparación en tiempo constante; límite de 120 peticiones por minuto e IP; el límite se puede bajar con `Limites:PermitLimit` | El límite no está calibrado con carga y un ataque distribuido lo esquiva; la clave no tiene rotación automática |
| Suplantación de la cuenta | Una sola cuenta fija; la clave no se guarda en el servidor, solo su huella SHA-256 en memoria | Quien obtiene la clave actúa como propietario hasta que se cambie en `.env` |
| Robo de la clave en el navegador | La web guarda `comicteca.clave` en `localStorage` y la envía como `Bearer`; la CSP bloquea scripts externos y `frame-ancestors 'self'` evita clickjacking | Un XSS en la propia web o el acceso físico al navegador permiten leerla; `localStorage` no se borra al cerrar la pestaña |
| Robo de la clave en Android | SecureStorage; `allowBackup=false`; `FLAG_SECURE`; sin copia ni transferencia; sin tráfico en claro salvo la excepción local de la prueba | No se ha probado en un móvil físico |
| Tráfico interceptado en la red de casa | La clave viaja en cada petición; la API y la web se sirven por HTTP en LAN | **Abierto:** no hay TLS en la pila local; quien esté en la misma red puede leer la clave |
| CSRF desde otra web | La API exige cabecera `Authorization`, no cookies, y CORS niega orígenes no declarados | El CORS solo limita navegadores; un cliente HTTP fuera del navegador no está sujeto a CORS |
| Cuerpo enorme o muchos campos | Tope global y por ruta; 1 MB también en importación; validación estricta de contratos y rechazo de campos extra | — |
| Rutas antiguas de alta libre | Retiradas en el mismo lote que el contrato nuevo; responden 404 con sesión y hay pruebas de que la cuenta no crea fichas | Las tablas heredadas `Series`/`Tomos` siguen en la base para conciliación |
| Inyección o corrupción de datos | EF Core parametriza; validación en dominio y API; importación y edición atómicas; claves únicas normalizadas | SQLite no está pensado para varios escritores simultáneos; no hay pruebas de concurrencia real entre peticiones |
| Inflado de respuestas o enumeración | Paginación con máximo 100; códigos y fichas inexistentes devuelven 404; errores de validación sin detalles internos | El listado de cuarentena y auditoría no está paginado más allá del límite de lectura |
| Repudio de escrituras | Interceptor de auditoría con cuenta, acción y entidad en la misma transacción de la escritura; rutas de lectura separadas | La base local no separa roles de base de datos: quien escribe el archivo puede borrar la auditoría |
| Pérdida de datos | Copia consistente con la API de respaldo de SQLite, archivo `0600` en carpeta `0700`, restauración probada en volumen limpio con huellas por tabla | La copia no es automática ni cifrada en reposo; depende de lanzar el script |
| Fuga por repositorio o CI | `.env`, `.datos/`, bases y `appsettings` locales ignorados; Gitleaks sobre el historial; sin credenciales en compose; secreto de BuildKit para el feed NuGet | La colección real no debe copiarse nunca al árbol ni a un commit |
| Cámara y código | El escaneo ocurre en el dispositivo; la API no recibe vídeo ni fotogramas; la búsqueda solo confirma o busca, nunca crea; entrada manual disponible | En web, HTTP por LAN no habilita `getUserMedia` salvo en localhost; falta probar en móvil real |
| Dependencias e imágenes | Versiones fijadas, Dependabot con auto-merge de parche y minor, CodeQL, auditoría NuGet, Trivy sobre las dos imágenes, usuario no root en ambos contenedores | Las imágenes base se actualizan al construir; no hay despliegue automático |
| Exposición fuera de casa | La pila no abre puertos fuera de la red doméstica ni publica sitios o imágenes; no hay túnel, proxy público ni dominio | El puerto de la API en LAN es alcanzable por cualquier dispositivo de la red; la clave es la única barrera |

## 3. Superficie de datos

- La base SQLite del volumen `comicteca_datos` contiene el Catálogo, las asociaciones, la cuarentena y la auditoría. No guarda fechas de compra o lectura, datos de pago, contactos ni identificadores de terceros.
- El CSV real se monta en solo lectura en `/import/coleccion.csv` y nada más arrancar se lee; la imagen contiene solo el CSV inventado de demostración.
- La copia de seguridad es un archivo SQLite autocontenido; no incluye la clave local ni el `.env`. Quien tenga el archivo lee la colección.
- `.env` contiene la clave local y el token de solo lectura de GitHub Packages; ambos viven fuera de Git con permisos restrictivos.

## 4. Lo que queda abierto

1. **TLS en LAN:** sin HTTPS, la clave y las respuestas viajan en claro dentro de la red doméstica. Se acepta mientras el uso sea solo en casa y la red sea de confianza; si se abre a más dispositivos o redes, hace falta TLS.
2. **Cámara web en HTTP:** `getUserMedia` exige contexto seguro; fuera de `localhost` el escáner de la web no está disponible. La alternativa es Android o entrada manual.
3. **Clave única sin rotación ni roles:** cambiar la clave invalida todas las sesiones, pero no hay caducidad ni permisos diferenciados. Es coherente con una sola cuenta.
4. **Copia manual:** el script de copia existe y se ha probado, pero no hay temporizador que lo ejecute ni alerta si falla.
5. **Auditoría en el mismo archivo:** sin roles de base de datos, la auditoría no es a prueba de un atacante con acceso de escritura al archivo.
6. **Cobertura y dispositivos reales:** faltan pruebas en móvil físico, cámara real y lector de pantalla; la interfaz de Blazor se cubre con e2e en Chromium.
7. **Tablas heredadas:** `Series` y `Tomos` siguen en el esquema para migración y conciliación; su retirada física está pendiente.

## 5. Cómo se mantiene

- Cada ruta nueva o cada control que cambie actualiza esta tabla y `docs/capacidades.md` en el mismo lote.
- Un estado sube solo con la prueba que lo sostiene; un diseño no es una validación.
- La página es publicable: no lleva direcciones reales, identificadores de cuenta ni datos de la colección.
