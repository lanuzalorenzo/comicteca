# 0022 — Migración a Docker local, clave local y catálogo propio

**Fecha:** 27 de diciembre de 2026
**Estado:** Aceptada (sustituida en parte por la [0023](0023-autenticacion-doble-modo-y-azure-preparado.md) el 28 de diciembre de 2026)

> **Nota de vigencia:** la pila local con Docker, SQLite, Copa y restauración, el Catálogo propio y la retirada de fuentes externas siguen vigentes. Los puntos 2 y 4 (clave local como única autenticación y SQLite como única persistencia) y el punto 5 (sin workflows de Azure ni `infra/`) quedan sustituidos por el [ADR 0023](0023-autenticacion-doble-modo-y-azure-preparado.md): la clave local sigue siendo el modo por defecto y Azure queda preparado, no desplegado. Los recursos de Azure se borraron el 28 de diciembre de 2026.

## De qué iba

La aplicación se había desplegado en Azure con Entra ID, Static Web Apps, Container Apps, Azure SQL, Log Analytics y publicación de imágenes. El propietario decidió que Comicteca viva solo en la red de casa con Docker local, que mantenga su parte en el portfolio público, que no se mezcle con el ZimaBoard y que no dependa de fuentes externas. La colección real debía cargarse limpia desde fuera de Git sin publicar nombres ni cifras.

## Qué decidí

1. **Pila local única.** Un solo `compose.yaml` con `api` y `web`. La web es Blazor WebAssembly servida por nginx, que reenvía `/api/` y `/health` a la API por la red de Compose y aplica las cabeceras de `docker/cabeceras.conf`. La API expone además su puerto en la red de casa para Android. La base SQLite vive en el volumen `comicteca_datos`; el CSV real se monta en solo lectura fuera de Git. La imagen solo lleva el conjunto de demostración.
2. **Clave local única.** `Autenticacion:TokenLocal` sustituye a Entra ID/OIDC en API, web y Android. La API no arranca sin la clave, compara su SHA-256 en tiempo constante y emite la cuenta fija `propietario`; `/health` es anónimo. La web guarda la clave en `localStorage` como `comicteca.clave`; Android en `SecureStorage`; cerrar sesión la borra.
3. **Catálogo propio.** Se retiran las fuentes externas, la procedencia, los adaptadores, la sincronización, los conflictos y sus pantallas, rutas y pruebas. Se conserva el modelo canónico del [ADR 0020](0020-catalogo-canonico-y-estados-de-cuenta.md) con Catálogo, Cuenta, «Tengo»/«Leído», búsqueda por EAN/ISBN, mantenimiento, importación, conciliación y cuarentena.
4. **Persistencia única.** Se elimina `Comicteca.Infrastructure.SqlServer`, la telemetría de Azure Monitor y las dependencias de nube. Solo queda SQLite con EF Core y trazas/métricas locales de OpenTelemetry. *(Sustituido en parte por el ADR 0023: SQL Server y Azure Monitor vuelven como opción preparada; SQLite sigue siendo el proveedor por defecto.)*
5. **Sin publicación ni despliegue automático.** Se eliminan los workflows de Static Web Apps y publicación de imágenes, la carpeta `infra/` con Bicep, las plantillas de Compose de producción e imágenes, los scripts de TLS/SWA/publicación y la publicación del APK en un canal privado. El CI compila, prueba, escanea imágenes y pasa Gitleaks; no publica binarios ni despliega. *(Sustituido en parte por el ADR 0023: los workflows y la infraestructura se recuperan como código preparado y solo se disparan a mano; no se publica ni despliega automáticamente.)*
6. **Datos y copias.** La colección real se limpia en una referencia privada fuera de Git y se carga en una base nueva. La base anterior del volumen local se preserva como copia. `scripts/comicteca-copia` escribe una copia UTC `0600` en una carpeta `0700` fuera del repositorio; `scripts/comicteca-restaura` restaura con confirmación y `scripts/comicteca-probar-restauracion` restaura en un volumen limpio comparando integridad, recuentos y huellas SHA-256 por tabla.
7. **Verificación local como puerta.** Build Release con `-warnaserror`, formato, pruebas .NET (API/dominio y contrato), núcleo Android, e2e web, privacidad, cabeceras contra nginx, pila Docker con CSV propio, copia/restauración y Gitleaks. La e2e Android se adapta a HTTP local y clave local y se mantiene en su workflow aparte.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Mantener Azure y solo añadir local | Transición gradual | El propietario pidió dejar de depender de Azure y retirar sus recursos; mantener dos despliegues duplica configuración y secretos |
| Usar el ZimaBoard como servidor | Ya está encendido | El propietario lo excluyó expresamente para no mezclar medios y aplicación |
| Mantener OIDC con un proveedor local | Tokens estándar | Añade un servicio de identidad para una sola cuenta; la clave local cubre el caso doméstico con menos piezas |
| Mantener las fuentes externas con el catálogo local | Menos altas manuales | El propietario pidió una aplicación sin integraciones de terceros; el catálogo es propio |
| Copiar la base con `cp` | Simple | Riesgo de copia inconsistente con WAL; se usa la API de respaldo de SQLite o la API detenida |
| Publicar el APK en un canal privado | Actualizaciones fáciles | Un artefacto de repo público lo descarga cualquiera; el APK se compila en el runner y se descarta |

## Qué gano y qué pierdo

- **Gano** una instalación doméstica reproducible con un comando, sin factura ni credenciales de nube, con copia y restauración probadas, y un catálogo y unos datos que no salen de casa.
- **Pierdo** el acceso desde fuera de casa, la disponibilidad gestionada y las copias automáticas en la nube. El transporte es HTTP en LAN y la cámara web no funciona fuera de `localhost` por la restricción de contexto seguro. No hay alta disponibilidad.
- **Asumo** que la red doméstica es de confianza, que una sola cuenta y una sola clave bastan hasta la fase 5 y que las copias se guardan fuera del equipo para no depender de un solo disco.

La retirada de Azure se completó el 28 de diciembre de 2026: el grupo de recursos de la fase 2 y el presupuesto de suscripción se borraron desde una sesión autenticada y la comprobación posterior no encontró recursos ni presupuestos de Comicteca en la suscripción. El detalle está en la [bitácora de la retirada](../../bitacora/2026-12-28-borrado-azure.md).

## Qué falta y qué queda pendiente

- **Conciliación real:** cargar la colección real no es conciliarla; la conciliación y la retirada física de `Series` y `Tomos` siguen pendientes.
- **Clientes:** falta repetir la e2e Android en emulador con la clave local, probar el móvil físico y la cámara real, y probar la web en Safari y lector de pantalla.
- **Detalle completo de la migración:** [`docs/migracion-local.md`](../migracion-local.md).

## Cómo se comprueba

- Build Release sin avisos, formato, 300 pruebas de API/dominio, 68 del contrato compartido, 216 del núcleo Android y autoprueba de rendimiento en verde el 27 de diciembre de 2026.
- `docker compose up -d --build` con el CSV montado: `api` y `web` sanas, `/health` anónimo, 401 sin clave o con clave incorrecta, 200 con `Bearer` y `/api/mi-coleccion` a través de nginx.
- `prueba-cabeceras.js` contra nginx: 43 comprobaciones en verde. E2e web y privacidad en verde en Chromium.
- `scripts/comicteca-copia`, `scripts/comicteca-probar-restauracion` y `scripts/comicteca-restaura`: copia `0600` en carpeta `0700`, integridad correcta y todas las tablas coincidentes.
- Gitleaks sobre el historial y revisión del diff antes del commit.
