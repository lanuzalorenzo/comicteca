# 30 de noviembre de 2026 — El despliegue vuelve a ser automático en `main`

Entrada ligada a la [publicación de la web](../infra/README.md) y al [procedimiento de pruebas](../docs/pruebas.md). El motivo del cambio va en el commit; aquí queda lo que se midió.

## Resultado observado

- Por decisión del propietario, cada integración en `main` desencadena el despliegue de la web sin una aprobación adicional. Se retiró la regla `required_reviewers` que se había aplicado por la mañana.
- La consulta a la API del entorno `swa` devuelve una sola regla, `branch_policy`, y la política de rama con `main` como única admitida.
- El ruleset `main` sigue exigiendo pull request, los siete checks con rama actualizada e historial lineal: el despliegue ocurre después de que el merge cumpla esas condiciones.

## Qué cierra

- La contradicción entre «workflow manual» y «publica en el push» queda resuelta en el sentido que pidió el propietario: la web se publica sola en cada fusión, sin compuerta de aprobación, y la documentación lo dice.

## Qué queda

- Comprobar en el despliegue de este mismo cambio que el run pasa de `queued` a `in_progress` sin `waiting`; el seguimiento de las publicaciones pasa a depender solo del CI de `main` y del resultado de cada despliegue.
