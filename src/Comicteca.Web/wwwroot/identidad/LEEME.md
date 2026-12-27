# Capa de identidad

Cabecera, pie, navegación, botones, insignias y tokens de la marca, en un paquete
que otra web consume tal cual. Funciona como el marco de una ventana: el
consumidor aporta el contenido y la capa, la estructura que lo sostiene. Vive en
`core` desde la versión 2.0.0; antes tenía su copia la web y esa copia deja de ser
la fuente.

## Qué hay

| Archivo | Qué es |
|---|---|
| `identidad.css` | Tokens de marca, superficies, estado, tipografía, espacio, forma e interacción; tipografía base, cabecera y nav, pie, botones, insignias, componentes reutilizables `ui-*` (tarjeta, campo, aviso, insignia, diálogo, vacío y esqueleto), foco y movimiento reducido; los párrafos de `.section-wrap` se limitan a 60ch |
| `plantilla.tpl` | Shell con marcadores `{{...}}` y bloques por perfil |
| `shell.py` | Compone una página con la plantilla: perfiles, nav, acciones, segundo árbol, metadatos y comprobación de marcadores |
| `menu.js` | Abre y cierra el menú en móvil y el segundo árbol; rótulo, foco y trampa de Tab; sin dependencias |
| `marca-tile.svg` | La baldosa de la marca, la misma que sirve la web |
| `SHA256SUMS` | Huellas del resto del paquete (todo menos las herramientas de preview) |
| `VERSION` | Versión del paquete; `identidad.css` la declara en su cabecera |
| `preview.py` | Compone `preview/index.html` con la plantilla y los recursos del propio paquete |
| `verificar.py` | Comprueba versión, huellas y preview; `--update` reescribe las huellas |
| `ejemplo/` | Sitio mínimo que usa el paquete; sirve de punto de partida |

## Preview y comprobación

```bash
python3 identidad/preview.py          # escribe identidad/preview/index.html
python3 identidad/verificar.py        # versión, huellas y preview
python3 identidad/verificar.py --update
```

La preview se compone con el CSS, la plantilla, el menú y la baldosa del
paquete, sin copiarlos a `_identidad/`. Es la comprobación visual de que la capa
sigue completa.

## Navegación

La nav admite enlaces y botones. Un enlace es la tupla `(href, etiqueta)`. Un
botón declara `accion` y el consumidor lo engancha con sus `data-*`: la capa no
sabe qué abre, solo emite el control accesible.

```python
nav=[
    ("index.html", "Inicio"),
    {"grupo": "Recursos"},                       # agrupa los enlaces siguientes
    ("biblioteca.html", "Biblioteca"),
    {"accion": "Buscar", "aria": "Buscar en el temario (Ctrl+K)",
     "datos": {"abrir-busqueda": ""}},
    {"accion": "Temario", "aria_controls": "arbol",
     "datos": {"abrir-arbol": ""}},
]
```

El botón sale como `<button type="button" class="nav-accion">`; si declara
`aria_controls`, apunta al panel y añade `aria-expanded`; `datos` añade `data-*`
sin que la capa sepa qué hacen. Reescribir ese HTML en el consumidor es un defecto.
Una acción cierra el grupo anterior: el grupo solo envuelve enlaces, así que un
botón no se anuncia dentro de «Recursos».

El segundo árbol es un `<nav>` propio que rellena el consumidor. Se pasa `arbol`
con `id`, `etiqueta` y `html`; se emite oculto (`hidden`) justo después de la
cabecera. `menu.js` lo abre y lo cierra con `data-abrir-arbol` y `aria-controls`,
mueve el foco al primer enlace y lo devuelve al botón con Escape. En móvil, el
árbol lleva un botón «Cerrar» al principio porque el disparador queda dentro del menú
plegado. El menú principal anuncia «Abrir menú» o «Cerrar menú», mete el foco en
el menú al abrirlo, no deja que Tab salga de él y lo devuelve al botón al
cerrarlo. Sin JavaScript, la navegación y el árbol se muestran enteros, el
disparador y el botón de cerrar desaparecen y, en móvil, la cabecera deja de ser
fija.

## Perfiles

El perfil decide qué se emite. No es un tema: es qué metadatos y qué enlaces
tienen sentido en ese sitio.

| | `publica` | `local` |
|---|---|---|
| Open Graph y Twitter | Sí | No |
| `canonical` | Sí | No |
| `robots` | Sin directiva | `noindex, nofollow` |
| Enlace al código | Sí, si se pasa `repo` | No |

Una web publicada usa `publica`. Un visor que solo escucha en `127.0.0.1` usa
`local`: no tiene sentido anunciar en redes una URL que nadie alcanza.

## Cómo se consume

El consumidor fija una etiqueta y no guarda el paquete en Git. La acción
`identidad` de `core` lo descarga en `_identidad/`, comprueba `SHA256SUMS` y
falla si una huella no cuadra; el directorio se ignora en `.gitignore` y se
genera igual en local con el script del consumidor:

```yaml
- uses: lanuzalorenzo/core/actions/identidad@v1.10
  with:
    version: identidad-v2.3.0
    destino: _identidad
```

La copia es la distribución, no una edición: si un archivo cambia, se sube la
versión del paquete. La etiqueta se crea al fusionar el cambio en `main`;
mientras no exista, el consumo queda **Pendiente**, no verde. El ejemplo copia a
`salida/_identidad/` solo los tres recursos que sirve la página; el paquete
completo, con `VERSION` y `SHA256SUMS`, se descarga igual para comprobar las
huellas.

## Puntos de extensión

El consumidor aporta sus datos y su reparto; no reescribe la plantilla. Además
de `titulo`, `descripcion`, `canonical` y `nav`:

| Campo | Qué hace |
|---|---|
| `contenido` | Se envuelve en `<main id="contenido">` dentro del marco |
| `cuerpo` | Sustituye el `<main>` completo cuando la web tiene su propio reparto; es excluyente con `contenido` y debe incluir un `<main id="contenido">` para el enlace de salto y `arriba` |
| `head_extra` | Metadatos y enlaces propios, antes de los estilos |
| `antes_cabecera` | Banda o aviso justo después del enlace de salto |
| `atributos_cuerpo` | Atributos del `<body>` (`class`, `data-*`) |
| `scripts` | Scripts propios al final del documento |
| `marca_svg` | Ruta de la baldosa si la web sirve la suya |
| `menu_js` | `""` desactiva el guion del paquete cuando la web ya lo aporta |
| `arbol` | Segundo árbol: `id`, `etiqueta` y `html` |
| `repo` | Enlace «Código de esta web» en el pie; se pasa al construir el `Sitio` |

La nav es del consumidor: el paquete no lleva una lista fija. Un enlace es
`(href, etiqueta)`; `{"grupo": "…"}` abre un grupo y `{"accion": …}` emite un
botón que el consumidor engancha con `data-*`. `actual` marca la sección, también
si el enlace es absoluto.

## Tokens y componentes

La capa declara la paleta operativa cerrada: base de marca (`--paper`,
`--paper-deep`, `--ink`, `--muted`, `--accent`, `--accent-hover`,
`--accent-dark`), superficies (`--surface`, `--surface-deep`, `--surface-hover`,
`--surface-selected`), líneas (`--line`, `--line-strong`), familia semántica de
estado (`--state-ok`, `--state-warn`, `--state-info`, `--state-neutral` con sus
alias `--state-valid`, `--state-partial`, `--state-design`, `--state-pending` y
fondos teñidos `--state-*-bg`), `--scrim`, escala tipográfica `--text-*`, espacio
`--space-1` a `--space-8`, forma `--radius-*` e interacción `--target-*`,
`--focus-*`, `--duration-*` y `--ease`. Los consumidores usan esos tokens, nunca
hex literales.

Los componentes reutilizables van prefijados con `ui-` para no chocar con clases
propias: `.ui-card` (y `.ui-card-interactive`, `.is-selected`), `.ui-field` con
`.ui-input` y `.ui-error`, `.ui-notice` con variantes `-ok`, `-warn`/`-error`,
`-info` y `-neutral`, `.ui-badge` con las mismas variantes semánticas y
`.ui-badge-solid`, `.ui-dialog`, `.ui-empty` y `.ui-skeleton`. Los botones
existentes (`.button`, `.button-light`, `.button-dark`, `.button-quiet`) se
mantienen y se añaden `.button-danger` y `.button-plain`.

Reglas de uso: `--line-strong` solo sobre superficies estáticas; sobre hover o
seleccionado el borde es `--accent`. El estado se comunica con texto, punto, borde
de su aviso, insignia teñida al 18 % o control sólido con texto `--paper`; nunca
como fondo de página, sección o tarjeta ni como adorno.

## Versión

`identidad.css` y `VERSION` dicen lo mismo. Cualquier cambio en el paquete
sube la versión; la etiqueta `identidad-vX.Y.Z` no se
mueve después de publicada. Un cambio incompatible —un marcador obligatorio nuevo,
un perfil retirado o un cambio de estructura de la plantilla— sube el mayor. Un
marcador opcional que `shell.py` resuelve solo, como `{{arbol}}`, entra en el
menor.
