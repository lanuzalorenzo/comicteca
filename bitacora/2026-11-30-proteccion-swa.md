# 30 de noviembre de 2026 — El entorno `swa` pasó a exigir aprobación

Entrada ligada a la [publicación de la web](../infra/README.md) y al [procedimiento de pruebas](../docs/pruebas.md). El motivo del cambio va en el commit; aquí queda lo que se midió.

## Resultado observado

- El workflow `SWA` se dispara con cada push a `main` desde el commit `4f97bb4`; `AGENTS.md`, `docs/pruebas.md`, `docs/capacidades.md`, `docs/plan.md` e `infra/README.md` seguían diciendo que era manual y que no publicaba con un push.
- El 30 de noviembre de 2026 el entorno `swa` devolvía `"protection_rules": []` y `can_admins_bypass: true`. La entrada del [28 de noviembre](2026-11-28-swa-recurso-y-entorno.md) daba la aprobación por puesta; la medición de hoy no permite saber si la regla llegó a existir y se retiró.
- El push del PR #71 publicó la web sin aprobación y el trabajo «Desplegar» terminó en verde ([run 46407047856](https://github.com/lanuzalorenzo/comicteca/actions/runs/46407047856)).

## Qué se hizo

- Se aplicó al entorno `swa` la regla `required_reviewers` con el propietario como revisor, `prevent_self_review` desactivado —solo hay una cuenta—, `can_admins_bypass` desactivado y una política de rama propia con `main` como única rama admitida.
- La verificación por API devuelve las reglas `required_reviewers` y `branch_policy`, `can_admins_bypass: false`, `deployment_branch_policy.custom_branch_policies: true` y la lista de ramas con `main` únicamente.
- La documentación pasó a describir el disparo por push con aprobación previa y el origen de la API (`inputs.api_url` o `SWA_API_URL`); la revisión del mismo día retiró la aprobación.

## Cierre

- La publicación de este mismo cambio pidió aprobación en el run y terminó en verde ([run 46409776663](https://github.com/lanuzalorenzo/comicteca/actions/runs/46409776663)): el entorno ya ejerce la regla.
- `AGENTS.md`, `docs/pruebas.md`, `docs/capacidades.md`, `docs/plan.md` e `infra/README.md` citaron ese run mientras la regla estuvo puesta; la revisión del mismo día retiró la cita.

## Revisión del mismo día

El propietario decidió que cada integración en `main` desencadene el despliegue sin una aprobación adicional. Se retiró `required_reviewers`; el entorno conserva solo la política de rama con `main`. El estado vigente está en [la entrada del despliegue automático](2026-11-30-despliegue-automatico.md).
