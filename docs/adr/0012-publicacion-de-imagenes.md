# 0012 — Publicación de imágenes: digest, SBOM y firma

**Fecha:** 21 de noviembre de 2026
**Actualizado:** 28 de diciembre de 2026
**Estado:** Aceptada (preparada; no se publica ni despliega automáticamente)

## De qué iba

Para desplegar la API en Container Apps hace falta una imagen en un registro con
traza de qué commit era y qué contiene. Una etiqueta como `latest` o `main` se
mueve: el día que se despliega y el día que se investiga un fallo pueden apuntar
a artefactos distintos. Y una imagen sin SBOM ni firma no permite decir qué
contiene ni quién la publicó.

Desde el 28 de diciembre de 2026 no hay ningún recurso de Azure desplegado y el
flujo queda preparado como código de portfolio: no se dispara con un push y no
se ha publicado nada desde ese día.

## Qué se decidió

1. **Se publican las dos imágenes con el mismo flujo.** Una matriz con
   `comicteca-api` y `comicteca-web` recorre construir, publicar, generar SBOM,
   firmar, atestar y verificar. La API se despliega desde el registro y la web se
   sirve como estáticos en Static Web Apps.
2. **En una pull request solo se construye; no se publica.** El trabajo de PR
   declara `packages: read`, no inicia sesión y no puede escribir en el
   registro. Un disparo manual sobre una rama distinta de `main` tampoco
   publica. Publicar exige `workflow_dispatch` sobre `main`.
3. **La referencia que se consume es el digest, no la etiqueta.** Las etiquetas
   quedan para leer el registro; el despliegue consume `@sha256:…`, que no se
   mueve. `deploy-api` recibe el digest del trabajo `publish` en un artefacto,
   valida el patrón exacto `ghcr.io/<propietario-en-minúsculas>/comicteca-api@sha256:<64 hex>`
   y lo aplica con `az containerapp update --image …`; `infra/main.bicep`
   también admite el digest en el parámetro `imagen`. El trabajo usa el entorno
   `api`, que debe exigir revisores obligatorios en GitHub.
4. **El SBOM se genera del artefacto publicado y se ata al digest.** Se pide el
   CycloneDX de la imagen que ya está en el registro y se adjunta con
   `cosign attest`, para que el inventario corresponda a lo que se va a
   ejecutar.
5. **La firma es sin clave y se verifica en el mismo run.** `cosign sign` con la
   identidad OIDC del workflow; la verificación exige el emisor de GitHub
   Actions y la identidad de este workflow y este ref. Publicar, firmar y
   verificar viven en el mismo trabajo.
6. **El registro es público y no pide credenciales para leer.** Publicar sí
   exige el token del workflow.
7. **La web se publica aunque no se despliegue desde su imagen.** Su despliegue
   es estático en Static Web Apps; la imagen se publica y escanea con la misma
   garantía.
8. **La comprobación vive en el CI.** El resumen del run imprime el digest y el
   SHA-256 del SBOM. No se afirma ningún run de publicación como validado desde
   el borrado de los recursos.

## Qué otras opciones había

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Construir en el despliegue | Una pieza menos que mantener | El artefacto que se despliega no es el que pasó el CI; sin firma ni SBOM |
| Publicar solo la API | Menos paquetes | La web queda como artefacto de segunda, con otro camino |
| Etiquetas mutables como referencia | Comodidad al escribir el despliegue | No se puede afirmar qué se ejecuta; rollback y auditoría se vuelven conjeturas |
| Firmar con clave propia | Control de la clave | Una clave más que custodiar y rotar; la identidad del workflow ya identifica quién publicó |
| Verificar en un job aparte | Jobs más cortos | Un fallo de verificación llega cuando el artefacto ya se dio por bueno |
| Publicar al fusionar en `main` | Un despliegue automático | El propietario decidió que nada se publique ni despliegue sin un disparo manual y aprobación; se retiró el disparo por push |

## Qué gano y qué pierdo

- **Gano** un artefacto trazable: commit, SBOM y firma apuntan al mismo digest,
  y el despliegue puede exigirlo.
- **Gano** un solo flujo para las dos imágenes y permisos acotados por trabajo.
- **Pierdo** un paquete público que mantener y versiones que se acumulan: la
  retención de paquetes en GHCR sigue sin regla.
- **Pierdo** la dependencia de `cosign`, `anchore/sbom-action` y las acciones
  fijadas por SHA, que hay que actualizar como cualquier otra.
- **No puedo afirmar** que el flujo de publicación y despliegue esté validado
  contra Azure: está escrito, revisado y sus guardas se comprueban en el CI, pero
  no se ha ejecutado desde el borrado de los recursos.
