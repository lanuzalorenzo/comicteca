# Qué puedo demostrar y qué no

Esta página separa lo validado de lo diseñado. Lo que digo de Comicteca está aquí con la prueba que lo sostiene; lo que no he probado aparece como pendiente. La última pasada local es del 28 de diciembre de 2026: 357 pruebas de `Comicteca.Tests`, 69 de `Comicteca.Client.Tests` y 261 de `Comicteca.App.Tests` en verde, e2e web en verde en los modos `Local` y `EntraId` de prueba. Los recursos de Azure se borraron el 28 de diciembre de 2026 y el código de Azure queda preparado, no desplegado.

## Cómo lo compruebo

```bash
export GH_PACKAGES_TOKEN="<pat-read:packages>"
dotnet restore Comicteca.slnx
dotnet build Comicteca.slnx -c Release -warnaserror
dotnet test Comicteca.slnx -c Release --no-build
dotnet format Comicteca.slnx --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

Las pruebas de navegador, cabeceras, Android, Docker, scripts de publicación/IaC y copia/restauración se detallan en [`pruebas.md`](pruebas.md).

## Qué está probado

| Capacidad | Dónde está | Cómo lo compruebo | Estado |
|---|---|---|---|
| Compila en Release sin avisos y el formato está limpio | Toda la solución | `dotnet build -c Release -warnaserror`, `dotnet format --verify-no-changes` | Validado en local el 28 de diciembre de 2026 |
| Dominio del Catálogo y de la cuenta | `Domain`, `Comicteca.Tests` | Pruebas de invariantes de colección, obra, ficha y EAN; asociaciones `Tengo`/`Leido` independientes, rechazo de `false/false`, borrado al quitar ambas marcas y borrado restringido de ficha en uso | Validado en local |
| API de «Mi colección» | `Api/Program.cs`, `EfMiColeccionReader`, `MiColeccionApiTests` | Paginación y filtros por texto y editorial, detalle de obra con `editorial`, normalización de página y tamaño, 400/404/401 sin sesión, 404 de rutas antiguas | Validado en local con SQLite y datos de demostración |
| Estados de cuenta | `PUT /api/cuenta/fichas/{id}/estado`, `EfEstadoCuentaWriter` | Las cuatro combinaciones de `Tengo`/`Leído`, `Leído` sin `Tengo`, borrado con `false/false`, rechazo de campos extra o ausentes y 404 de ficha inexistente | Validado en local |
| Catálogo y mantenimiento | `/api/biblioteca/fichas`, `EfMantenimientoBiblioteca` | Búsqueda paginada y filtrada, ficha por id, alta, edición, baja con 409 si hay `Tomo` heredado, importación CSV atómica con errores por fila y campo | Validado en local |
| Búsqueda por EAN/ISBN | `Validacion.NormalizarCodigo`, `CodigoEan` | Normalización de espacios, guiones, ISBN-10 y UPC-A; dígito de control; 200/400/404; paridad entre dominio y contrato | Validado en local |
| Conciliación y cuarentena | `EfConciliacionColeccion`, `EfCuarentenaReader`, `Cuarentena.razor`, `CuarentenaPage` | Enlace por código o por título/editorial/número, idempotencia, filas no resueltas en cuarentena de solo lectura, sin acciones de escritura | Validado en local |
| Auditoría | `AuditoriaInterceptor`, `/api/auditoria` | Registro de altas, cambios y bajas con la cuenta activa; lectura acotada con límite | Validado en local |
| Autenticación local | `Api/Autenticacion.cs`, `Web/Autenticacion.cs`, `Acceso.razor`, `App.Core/Seguridad.cs` | La API no arranca sin `Autenticacion:TokenLocal` en modo `Local`; comparación SHA-256 en tiempo constante; `/health` anónimo; 401 sin clave o con clave incorrecta; login, logout y persistencia en web; login inline, logout y SecureStorage en Android; limpieza de claves anteriores | Validado en local con pruebas de contrato y e2e |
| Autenticación Entra ID (preparada) | `Api/Autenticacion.cs`, `AutenticacionEntraIdTests`, `Web/Autenticacion.cs`, `tests/e2e/idp-prueba.js`, `prueba-entra.js`, `App/Servicios/AutenticacionMsal.cs`, `App.Tests` | `Autenticacion:Modo` ausente o `Local` usa clave; `EntraId` exige `Authority`, `Audience` y `CuentaPermitida`, valida `oid` y opcionalmente `azp` de `ClientesPermitidos`, rechaza `ClientePermitido` y modo desconocido, falla al arrancar sin configuración; web con MSAL exige HTTPS o direcciones locales de prueba, muestra configuración ausente y error de arranque; e2e web completa contra emisor OIDC local con HTTPS efímero; Android valida configuración, renueva 2 min antes y limpia claves entre modos con doble de MSAL; prueba de falta de autoridad/audiencia/cliente y 403 por `oid`/`azp` | **Validado en local con emisor de prueba**; **Parcial**: sin tenant real ni APK |
| Web en Chromium | `tests/e2e/prueba-web.js`, `tests/e2e/prueba-entra.js` | Modo local: sesión con clave incorrecta y correcta, listado paginado, filtros, búsqueda y cámara simulada, detalle y estados, Catálogo, importación, cuarentena, diagnóstico, privacidad, cierre y cinco anchos de 320 a 1440 px. Modo Entra ID: login OIDC de prueba, token en almacenamiento de sesión, diagnóstico, recarga, cierre, configuración ausente y error de arranque, cinco anchos | Validado en local el 28 de diciembre de 2026: local con 171 comprobaciones en verde y 1 observada (la API no revoca una clave copiada tras cerrar sesión); Entra ID de prueba en verde |
| Aviso de privacidad | `tests/e2e/prueba-privacidad.js` | Texto y enlaces del aviso, acceso desde la entrada, sin desbordamiento a 320/375/1024 px | Validado en local el 27 de diciembre de 2026: 27 comprobaciones en verde |
| Cabeceras de la web | `tests/e2e/prueba-cabeceras.js`, `docker/cabeceras.conf`, `docker/cabeceras.prod.conf` | `nosniff`, `SAMEORIGIN`, `no-referrer`, `Permissions-Policy`, CSP sin orígenes externos, hashes y caché de estáticos | Validado contra nginx de la pila local el 27 de diciembre de 2026: 43 comprobaciones en verde; cabeceras del perfil de producción validadas con nginx 1.30.7 en un contenedor local el 28 de diciembre de 2026, sin desplegar |
| Pila Docker local | `compose.yaml`, `src/Comicteca.Api/Dockerfile`, `src/Comicteca.Web/Dockerfile` | `docker compose up` con API y web sanas, proxy `/api/` y `/health`, siembra desde CSV montado, login web y `/api/mi-coleccion`; la base sobrevive a `down` | Validado en local el 27 de diciembre de 2026 |
| Copia y restauración | `scripts/comicteca-copia`, `scripts/comicteca-restaura`, `scripts/comicteca-probar-restauracion` | Copia UTC `0600` en carpeta `0700`, integridad SQLite, restauración en volumen limpio con igualdad de integridad, recuentos y huellas SHA-256 por tabla | Validado en local el 27 de diciembre de 2026 |
| SQL Server preparado | `Comicteca.Infrastructure.SqlServer`, `ConfiguracionDatos`, `ProveedorTests`, `scripts/comicteca-bd` | Cadena de cinco migraciones hasta `AsociacionesCuenta`, snapshot alineado con el modelo actual, `HasPendingModelChanges` falso, validación de `Datos:Proveedor`, `Comicteca` y `ComictecaMigraciones` obligatorias y distintas, sin agrupación y con `Encrypt=Strict` y `TrustServerCertificate=false`; ensayo de integración con SQL Server 2025 en contenedor desechable, dos identidades y TLS estricto | **Validado en local el 28 de diciembre de 2026** con el ensayo manual `scripts/comicteca-bd`; no se ejecuta en CI y **Azure SQL no está desplegado** |
| Azure y publicación preparados | `infra/`, `compose.prod.yaml`, `compose.imagen.yaml`, `docker/*.prod.conf`, `scripts/comicteca-sesion`, `comicteca-bd`, `comicteca-tls`, `preparar-swa.py`, `comprobar-nombres-iac.py`, `humo-api-publicada.sh`, `.github/workflows/container-publish.yml`, `.github/workflows/swa.yml` | Bicep compila sin avisos; `comprobar-nombres-iac.py --autoprueba` (14 recursos en 2 plantillas); `preparar-swa.py --autoprueba` y ensayo sobre web publicada; `humo-api-publicada.sh --autoprueba`; valores de sesión del publish fallan con `ExigirSesion` y sin `ClientId`; `comprobar-web-publicada.sh` con y sin `--exigir-sesion`; workflows solo manuales sobre `main` con entornos `api`/`swa`; CI compila Bicep y escanea IaC, imágenes y artefactos; perfil de nginx de producción validado en local con `nginx -t` y cabeceras únicas en `/`, `/_framework/`, `/api/`, `/health` y la redirección HTTP | **Validado estáticamente en local el 28 de diciembre de 2026**; **sin desplegar**: no hay recursos de Azure, GHCR publicado ni entornos configurados en GitHub |
| Controles compartidos | `LL.Security`, `LL.Hosting` y pruebas de la API | CORS de denegación por defecto, cabeceras, límite 120/min con 429, tope de cuerpo 413, ProblemDetails 500 y `/health` | Validado en local y CI |
| Secretos y dependencias | Gitleaks, Dependabot, CodeQL, Trivy y auditoría NuGet | Escaneo del historial completo, Dependabot con auto-merge de parche y minor, análisis estático y escaneo de imágenes | Configurado en CI |
| Cliente Android | `App.Core`, `App`, `Comicteca.App.Tests`, `tests/e2e/android` | 261 pruebas del núcleo en verde el 28 de diciembre de 2026, con sesión local y Entra ID de prueba, SecureStorage, renovación, «Mi colección», detalle, Catálogo, Privacidad, diagnóstico y cuarentena; el APK no se pudo compilar en el equipo local por falta de Android SDK/JDK | **Parcial**: CI compila el APK; faltan e2e en emulador, móvil físico, tableta, cámara real y prueba contra tenant real |
| Recursos de Azure | Suscripción del propietario | Grupo de recursos y presupuesto borrados y comprobados sin restos el 28 de diciembre de 2026 | **Validado**: no queda ningún recurso de Comicteca desplegado |

## Lo que no puedo decir

- **La colección real no se publica.** Está cargada en la pila local desde un CSV montado fuera de Git y verificada por la copia/restauración; no se publican nombres, recuentos ni rutas.
- **El modo Entra ID no se ha probado contra un tenant real.** La e2e usa un emisor OIDC local con certificado efímero; los registros de aplicaciones en Entra están documentados pero no creados desde que se borraron los recursos de Azure. Tampoco se ha probado el APK con MSAL en un dispositivo.
- **Azure está preparado, no desplegado.** No hay grupo de recursos, Static Web Apps, Container Apps, Azure SQL, Log Analytics ni presupuesto activo. Bicep se compila y se escanea estáticamente; los workflows manuales y los entornos `api`/`swa` de GitHub no se han ejecutado.
- **SQL Server solo se ha validado en local en un contenedor desechable.** El ensayo `scripts/comicteca-bd` levantó SQL Server 2025 el 28 de diciembre de 2026 con `Encrypt=Strict`, dos identidades y denegaciones comprobadas; no se ejecuta en el CI, no hay Azure SQL desplegado y no hay copia/restauración de SQL Server probada.
- **No hay notificación de novedades.** La fase 4 sigue en diseño.
- **La cámara no se ha probado en un móvil físico ni en un navegador real.** Las pruebas usan escáner falso o simulan la cámara; en HTTP por LAN la web no tiene contexto seguro para `getUserMedia`, así que el escáner fiable es el de Android y la entrada manual sigue disponible.
- **El cliente Android no se ha probado en un móvil físico.** El núcleo pasa sus 261 pruebas en Linux; la compilación del APK en este equipo quedó bloqueada por falta de Android SDK/JDK y la e2e de emulador adaptada a clave local queda pendiente de repetir.
- **No hay prueba de carga ni calibración del límite por IP.** El umbral de 120 peticiones por minuto no está medido con tráfico real; el CORS solo limita navegadores y el límite no detiene un ataque distribuido.
- **El CORS solo limita navegadores.** No autentica ni protege de otros clientes.
- **El transporte es HTTP en la red doméstica.** La clave local protege el acceso a la API; no cifra el tráfico. El perfil TLS de producción está preparado y no desplegado.
- **La cobertura se mide en el contrato compartido y en el núcleo Android.** Umbral del 80 % de línea en `Comicteca.Client` y del 70 % en `Comicteca.App.Core`; la interfaz de Blazor no tiene pruebas de componente y la cubre la e2e en Chromium.
- **La interfaz no se ha revisado con lector de pantalla ni en Safari.**
- **Las tablas heredadas `Series` y `Tomos` siguen en la base** para migración y conciliación, aunque la API no las expone. Su retirada física queda pendiente.
- **El camino de vuelta de una copia en Azure SQL no está probado:** solo existe la copia/restauración local de SQLite; no hay base SQL Server desplegada.
- **El botón de escanear de la web no funciona en HTTP fuera de localhost por la restricción de contexto seguro del navegador.** Queda documentado como límite de la instalación local.

El detalle por endpoint, la amenaza que cubre cada control y lo que queda abierto están en [modelo-de-amenaza.md](modelo-de-amenaza.md).
