# Migración de Azure y Entra ID a Docker local

Registro de la migración del 27 de diciembre de 2026 y de la retirada de recursos de Azure del 28 de diciembre de 2026. Comicteca dejó de depender de servicios en la nube: ahora se sirve solo en la red de casa con Docker local, autenticación por clave local y SQLite. El repositorio y la colección siguen siendo los mismos; lo que cambia es dónde y cómo se ejecuta.

## Qué se retiró

- **Identidad externa:** registro de aplicaciones y tenant de Entra ID, MSAL en web y Android, validación JWT/OIDC en la API, emisor OIDC de prueba del e2e y todas las claves `Autenticacion__Authority`, `Autenticacion__Audience`, `Autenticacion__CuentaPermitida` y `Autenticacion__ClientId`. También desaparecieron las variables de sesión de la web y Android y el esquema de retorno `msal`.
- **Hosting en Azure:** Static Web Apps, Container Apps, Azure SQL, Log Analytics/Azure Monitor y el resto de recursos de la fase 2. Se eliminaron los workflows de publicación y despliegue, la carpeta `infra/` con Bicep, los scripts de TLS/SWA y las plantillas de Compose de producción e imágenes.
- **Persistencia SQL Server:** el proyecto `Comicteca.Infrastructure.SqlServer` y sus migraciones. La única persistencia es SQLite con migraciones de EF Core; la migración `QuitarFuentesExternas` retira las tablas que ya no tenían uso.
- **Fuentes externas:** endpoints `/api/fuentes*`, consultas de procedencia, adaptadores HTTP, sincronización, conflictos, mapeos y sus pantallas y pruebas. El Catálogo es propio: no descarga catálogos de terceros ni guarda URL, selectores o credenciales de fuentes.
- **Telemetría de nube:** el exportador y la instrumentación ligados a Azure Monitor. La API conserva trazas y métricas locales de OpenTelemetry y el cliente Android su diagnóstico y archivo local.
- **Distribución de imágenes y binarios:** la publicación de imágenes en GHCR con firma y la publicación del APK en un canal privado. El CI construye y escanea, pero no publica nada.

## Qué se quedó y cómo funciona ahora

- **Un solo `compose.yaml`:** dos servicios, `api` y `web`. La web es Blazor WebAssembly servida por nginx y reenvía `/api/` y `/health` a la API por la red de Compose; la API se expone además en la red de casa para Android. La base vive en el volumen `comicteca_datos` (`/data/comicteca.db`); el CSV real se monta en solo lectura desde una ruta externa a Git.
- **Clave local:** `Autenticacion:TokenLocal` es la única clave. La API compara su SHA-256 en tiempo constante, emite la identidad fija `propietario` y no arranca si la clave está vacía. La web valida la clave contra la API, la guarda en `localStorage` como `comicteca.clave` y la envía como `Bearer`; Android la guarda en SecureStorage y la usa como token, sin validarla hasta la primera llamada. Cerrar sesión borra la clave. `/health` es anónimo y no devuelve datos.
- **Catálogo y cuenta:** se conserva el modelo de Catálogo local de colecciones, obras y fichas y las asociaciones de cuenta con «Tengo» y «Leído» independientes. La cuenta no crea fichas; la administración del Catálogo, la importación CSV, la conciliación y la cuarentena siguen disponibles para el propietario.
- **Datos reales:** la colección se limpió en una referencia privada fuera de Git, sin publicar nombres ni cifras, y se carga en el arranque de una base vacía. La base anterior del volumen local se preservó como copia antes de sembrar de nuevo. La imagen de la API solo contiene el conjunto inventado de demostración; la pila local lo sustituye con el CSV montado.
- **Copia y restauración:** `scripts/comicteca-copia` escribe una copia UTC con permisos `0600` en un destino `0700` fuera del repositorio; `scripts/comicteca-restaura` reemplaza la base con confirmación; `scripts/comicteca-probar-restauracion` restaura en un volumen limpio y compara integridad, recuentos y huellas SHA-256 por tabla.
- **Verificación local:** compilación Release con `-warnaserror`, formato, pruebas .NET, contrato compartido, núcleo Android, e2e web, privacidad, cabeceras contra nginx, Gitleaks y prueba de copia/restauración. El detalle está en [`pruebas.md`](pruebas.md) y el estado en [`capacidades.md`](capacidades.md).

## Recursos de Azure

El 28 de diciembre de 2026 se borraron el grupo de recursos de la fase 2 —Static Web Apps, Container Apps, Azure SQL, Log Analytics, identidades y el resto de sus recursos— y el presupuesto mensual de la suscripción que había creado el despliegue. La comprobación posterior con Azure Management confirmó que no quedaba ningún recurso ni presupuesto asociado a Comicteca en la suscripción; no se tocaron los recursos ajenos al proyecto. El código, el CI y la documentación ya no necesitan el tenant ni la suscripción, y no se guardaron credenciales en Git. El detalle está en la [bitácora de la retirada](../bitacora/2026-12-28-borrado-azure.md).

## Límites que asume la migración

- Solo red doméstica: HTTP en LAN no es un transporte seguro frente a quien ya esté dentro de la red; la clave local protege el acceso a la API, no el tráfico.
- La cámara web necesita contexto seguro; en HTTP por LAN el escáner fiable es el de Android, y la entrada manual del código sigue disponible en ambos clientes.
- No hay alta disponibilidad ni copia automática en la nube: la copia se lanza con el script y se verifica restaurándola.
- Una sola cuenta y una sola clave, sin rotación automática ni permisos por rol; cambiar la clave invalida las sesiones guardadas.
- No se notifican novedades todavía: la fase 4 sigue en diseño.
