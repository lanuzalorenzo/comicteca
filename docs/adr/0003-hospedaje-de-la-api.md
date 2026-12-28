# 0003 — Hospedaje local con Docker Compose

**Fecha:** 3 de noviembre de 2026 (reescrito el 27 de diciembre de 2026; matizado el 28 de diciembre de 2026)
**Estado:** Aceptada (la pila local es el modo diario; Azure preparado y sin desplegar, ver [ADR 0022](0022-migracion-a-docker-local.md) y [ADR 0023](0023-autenticacion-doble-modo-y-azure-preparado.md))

> **Nota de vigencia:** la pila local con Docker Compose sigue siendo la decisión de uso diario. El [ADR 0023](0023-autenticacion-doble-modo-y-azure-preparado.md) recupera la plantilla de Azure y los workflows manuales como código preparado, sin recursos desplegados desde el 28 de diciembre de 2026. La autenticación admite `Local` (por defecto) o `EntraId` según configuración.

## De qué iba

La primera versión preveía Azure: Static Web Apps para la web, Container Apps para la API, Azure SQL para la base, Azure Functions para el aviso diario y Log Analytics para la telemetría. Esa decisión se retiró el 27 de diciembre de 2026: el propietario decidió que Comicteca viva solo en la red de casa con Docker local, sin mezclarla con el servidor de medios ni publicar nada en internet.

## Qué decidí

- **Una sola pila local:** `compose.yaml` con dos servicios, `api` y `web`.
- **API:** imagen .NET publicada en Release; escucha en el puerto `5094` (configurable con `COMICTECA_API_PUERTO`) para la web y para el cliente Android en la red de casa. La base SQLite vive en el volumen `comicteca_datos` y el CSV real se monta en solo lectura desde fuera de Git.
- **Web:** imagen nginx con los estáticos de Blazor y un proxy de `/api/` y `/health` hacia la API por la red de Compose; escucha en el puerto `5077` (configurable con `COMICTECA_WEB_PUERTO`).
- **Acceso:** una clave local obligatoria (`Autenticacion:TokenLocal`); sin ella la API no arranca. No hay dirección pública, TLS ni proveedores de identidad externos.
- **Aviso diario (fase 4):** sigue en diseño; si se implementa, será un proceso local programado, separado de la API, no un servicio en la nube.
- **Imágenes:** se construyen en local o en el CI para escanearlas; no se publican en un registro externo.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Azure Container Apps + Static Web Apps + Azure SQL | Acceso desde cualquier sitio y copias gestionadas | Coste y credenciales externas para una aplicación personal que solo se usa en casa; el propietario decidió no publicarla |
| Una máquina virtual o servidor propio | Control total | Más administración y otra pieza que mantener; el ZimaBoard se reserva para medios y no se mezcla con esto |
| Functions para la API | Sin contenedor | Saca migraciones y arranque del host, no sobrevive SQLite en su sistema de ficheros |
| Ejecutar solo `dotnet run` en el portátil | Menos piezas | No deja la aplicación disponible en la red de casa para el móvil ni reproducible tras reiniciar |

## Qué gano y qué pierdo

- **Gano** una pila reproducible con un comando, sin factura ni secretos de nube, con copia y restauración verificables en local y el mismo código para web y Android.
- **Pierdo** el acceso desde fuera de casa y la disponibilidad gestionada. Si el equipo está apagado, la aplicación no responde; no hay alta disponibilidad ni copia automática en la nube.
- **Asumo** que la red doméstica es de confianza y que el transporte HTTP en LAN no se cifra; la clave protege el acceso a la API, no el tráfico. No se exponen los puertos fuera de casa.
