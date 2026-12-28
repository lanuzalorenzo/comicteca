# Qué puedo demostrar y qué no

Esta página separa lo validado de lo diseñado. Lo que digo de Comicteca está aquí con la prueba que lo sostiene; lo que no he probado aparece como pendiente. La última pasada local es del 27 de diciembre de 2026 y la retirada de recursos de Azure se comprobó el 28 de diciembre de 2026.

## Cómo lo compruebo

```bash
export GH_PACKAGES_TOKEN="<pat-read:packages>"
dotnet restore Comicteca.slnx
dotnet build Comicteca.slnx -c Release -warnaserror
dotnet test Comicteca.slnx -c Release --no-build
dotnet format Comicteca.slnx --verify-no-changes --no-restore
gitleaks detect --source . --redact --verbose --exit-code 2
```

Las pruebas de navegador, cabeceras, Android, Docker y copia/restauración se detallan en [`pruebas.md`](pruebas.md).

## Qué está probado

| Capacidad | Dónde está | Cómo lo compruebo | Estado |
|---|---|---|---|
| Compila en Release sin avisos y el formato está limpio | Toda la solución | `dotnet build -c Release -warnaserror`, `dotnet format --verify-no-changes` | Validado en local el 27 de diciembre de 2026 |
| Dominio del Catálogo y de la cuenta | `Domain`, `Comicteca.Tests` | Pruebas de invariantes de colección, obra, ficha y EAN; asociaciones `Tengo`/`Leido` independientes, rechazo de `false/false`, borrado al quitar ambas marcas y borrado restringido de ficha en uso | Validado en local |
| API de «Mi colección» | `Api/Program.cs`, `EfMiColeccionReader`, `MiColeccionApiTests` | Paginación y filtros por texto y editorial, detalle de obra con `editorial`, normalización de página y tamaño, 400/404/401 sin sesión, 404 de rutas antiguas | Validado en local con SQLite y datos de demostración |
| Estados de cuenta | `PUT /api/cuenta/fichas/{id}/estado`, `EfEstadoCuentaWriter` | Las cuatro combinaciones de `Tengo`/`Leído`, `Leído` sin `Tengo`, borrado con `false/false`, rechazo de campos extra o ausentes y 404 de ficha inexistente | Validado en local |
| Catálogo y mantenimiento | `/api/biblioteca/fichas`, `EfMantenimientoBiblioteca` | Búsqueda paginada y filtrada, ficha por id, alta, edición, baja con 409 si hay `Tomo` heredado, importación CSV atómica con errores por fila y campo | Validado en local |
| Búsqueda por EAN/ISBN | `Validacion.NormalizarCodigo`, `CodigoEan` | Normalización de espacios, guiones, ISBN-10 y UPC-A; dígito de control; 200/400/404; paridad entre dominio y contrato | Validado en local |
| Conciliación y cuarentena | `EfConciliacionColeccion`, `EfCuarentenaReader`, `Cuarentena.razor`, `CuarentenaPage` | Enlace por código o por título/editorial/número, idempotencia, filas no resueltas en cuarentena de solo lectura, sin acciones de escritura | Validado en local |
| Auditoría | `AuditoriaInterceptor`, `/api/auditoria` | Registro de altas, cambios y bajas con la cuenta local; lectura acotada con límite | Validado en local |
| Autenticación local | `Api/Autenticacion.cs`, `Web/Autenticacion.cs`, `Acceso.razor`, `App.Core/Seguridad.cs` | La API no arranca sin `Autenticacion:TokenLocal`; comparación SHA-256 en tiempo constante; `/health` anónimo; 401 sin clave o con clave incorrecta; login, logout y persistencia en web; login inline, logout y SecureStorage en Android; limpieza de claves anteriores | Validado en local con pruebas de contrato y e2e |
| Web en Chromium | `tests/e2e/prueba-web.js` | Sesión local, acceso con clave incorrecta y correcta, listado paginado, filtros, búsqueda y cámara simulada, detalle y estados, Catálogo, importación, cuarentena, diagnóstico, privacidad, cierre de sesión y cinco anchos de 320 a 1440 px | Validado en local el 28 de diciembre de 2026: 171 comprobaciones en verde y 1 observada (la API no revoca una clave copiada tras cerrar sesión) |
| Aviso de privacidad | `tests/e2e/prueba-privacidad.js` | Texto y enlaces del aviso, acceso desde la entrada, sin desbordamiento a 320/375/1024 px | Validado en local el 27 de diciembre de 2026: 27 comprobaciones en verde |
| Cabeceras de la web | `tests/e2e/prueba-cabeceras.js`, `docker/cabeceras.conf` | `nosniff`, `SAMEORIGIN`, `no-referrer`, `Permissions-Policy`, CSP sin orígenes externos, hashes y caché de estáticos | Validado contra nginx de la pila local el 27 de diciembre de 2026: 43 comprobaciones en verde |
| Pila Docker local | `compose.yaml`, `src/Comicteca.Api/Dockerfile`, `src/Comicteca.Web/Dockerfile` | `docker compose up` con API y web sanas, proxy `/api/` y `/health`, siembra desde CSV montado, login web y `/api/mi-coleccion`; la base sobrevive a `down` | Validado en local el 27 de diciembre de 2026 |
| Copia y restauración | `scripts/comicteca-copia`, `scripts/comicteca-restaura`, `scripts/comicteca-probar-restauracion` | Copia UTC `0600` en carpeta `0700`, integridad SQLite, restauración en volumen limpio con igualdad de integridad, recuentos y huellas SHA-256 por tabla | Validado en local el 27 de diciembre de 2026 |
| Controles compartidos | `LL.Security`, `LL.Hosting` y pruebas de la API | CORS de denegación por defecto, cabeceras, límite 120/min con 429, tope de cuerpo 413, ProblemDetails 500 y `/health` | Validado en local y CI |
| Secretos y dependencias | Gitleaks, Dependabot, CodeQL, Trivy y auditoría NuGet | Escaneo del historial completo, Dependabot con auto-merge de parche y minor, análisis estático y escaneo de imágenes | Configurado en CI |
| Cliente Android | `App.Core`, `App`, `Comicteca.App.Tests`, `tests/e2e/android` | 217 pruebas del núcleo en verde; compilación Release; login con clave local, SecureStorage, «Mi colección», detalle, Catálogo, Privacidad, diagnóstico, cuarentena y cierre de sesión | **Parcial**: pruebas y compilación validadas en local; e2e en emulador pendiente de repetir tras la migración a clave local |
| Recursos de Azure | Fase 2 anterior | Código, CI y documentación sin dependencia de Azure; grupo de recursos y presupuesto de suscripción borrados y comprobados sin restos de Comicteca | **Validado**: recursos y presupuesto retirados el 28 de diciembre de 2026; la suscripción no conserva ninguno de Comicteca |

## Lo que no puedo decir

- **La colección real no se publica.** Está cargada en la pila local desde un CSV montado fuera de Git y verificada por la copia/restauración; no se publican nombres, recuentos ni rutas.
- **No hay notificación de novedades.** La fase 4 sigue en diseño.
- **La cámara no se ha probado en un móvil físico ni en un navegador real.** Las pruebas usan escáner falso o simulan la cámara; en HTTP por LAN la web no tiene contexto seguro para `getUserMedia`, así que el escáner fiable es el de Android y la entrada manual sigue disponible.
- **El cliente Android no se ha probado en un móvil físico.** El emulador API 35 sirvió para compilar e instalar el APK y ejecutar la e2e con la arquitectura anterior; la e2e adaptada a la clave local queda pendiente de repetir.
- **No hay prueba de carga ni calibración del límite por IP.** El umbral de 120 peticiones por minuto no está medido con tráfico real; el CORS solo limita navegadores y el límite no detiene un ataque distribuido.
- **El CORS solo limita navegadores.** No autentica ni protege de otros clientes.
- **El transporte es HTTP en la red doméstica.** La clave local protege el acceso a la API; no cifra el tráfico. No hay TLS ni HSTS en esta pila.
- **La cobertura se mide en el contrato compartido y en el núcleo Android.** Umbral del 80 % de línea en `Comicteca.Client` y del 70 % en `Comicteca.App.Core`; la interfaz de Blazor no tiene pruebas de componente y la cubre la e2e en Chromium.
- **La interfaz no se ha revisado con lector de pantalla ni en Safari.**
- **Las tablas heredadas `Series` y `Tomos` siguen en la base** para migración y conciliación, aunque la API no las expone. Su retirada física queda pendiente.
- **El camino de vuelta de una copia completa en producción ya no aplica:** solo existe la pila local; la restauración se prueba en un volumen limpio, no sobre la base viva.
- **El botón de escanear de la web no funciona en HTTP fuera de localhost por la restricción de contexto seguro del navegador.** Queda documentado como límite de la instalación local.

El detalle por endpoint, la amenaza que cubre cada control y lo que queda abierto están en [modelo-de-amenaza.md](modelo-de-amenaza.md).
