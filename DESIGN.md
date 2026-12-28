# DESIGN.md — Especificación de interfaz de Comicteca

> **Estado:** Parcial. **Fecha:** 2026-12-27. **Rama:** `feat/rediseno-interfaz`.
> Especificación aprobada e implementada sobre la capa de identidad **2.3.0**
> (`identidad/VERSION`; etiqueta `identidad-v2.3.0` publicada en `core` el 28 de diciembre de 2026). Web
> medido en Chromium a 320, 375, 768, 1024 y 1440 px en 6 pantallas base (30 medidas),
> 8 estados vacíos o de sesión (40 medidas y capturas), 4 estados de interacción —carga,
> error con reintento, éxito y deshabilitado— (20 medidas y capturas), panel de filtros
> en carga fresca (5 anchos × estado inicial y pulsado), medida de líneas en `ch`
> (30 comprobaciones), sin desbordamiento ni fuentes menores de 11 px; medidos también
> zoom al 200 % (4 medidas), `prefers-reduced-motion`, recorrido de teclado (35 pasos,
> 35 con foco visible), menú y diálogo modal con teclado y trampa de foco y contraste
> sobre píxel renderizado (56 pares, 0 fallos). Veredicto de la ronda final de
> `revisor-visual`: **Apta con observaciones** (27 de diciembre de 2026), sin hallazgos
> bloqueantes, altos ni medios; las dos bajas de la ronda —padding 16/20 y selectores de
> medida— quedaron corregidas y remedidas. La etiqueta `identidad-v2.3.0` quedó publicada
> en `core` el 28 de diciembre de 2026. Android queda **Parcial**: 217
> pruebas del núcleo en verde y APK Release compilado sin avisos; la e2e adaptada a la
> clave local y a los últimos ajustes de paridad queda pendiente de repetir en emulador,
> sin captura real posible por `FLAG_SECURE` ni medición en tableta o dispositivo físico.
> Los ratios de contraste de §2.4 siguen **calculados** con la fórmula WCAG 2.x
> sobre el hex resuelto y se comprobaron sobre píxel real según §8. Lo que no se pueda
> medir se declara `no medido`.
>
> **Alcance:** `src/Comicteca.Web` (Blazor WebAssembly) y `src/Comicteca.App` (Android
> MAUI), con los textos y reglas compartidas de `src/Comicteca.Client`. No cambia
> endpoints, DTOs, invariantes ni pruebas de API. `src/Comicteca.Web/wwwroot/identidad/*`
> es copia verificada del paquete `2.3.0` y no se edita a mano; se regenera con sus
> huellas (`SHA256SUMS`) al subir de versión.
>
> **Regla de este documento:** la plantilla común de web y Android es una; cambia el
> soporte (Razor/CSS frente a XAML/controles nativos), no el sistema visual. Lo que se
> marca como «plataforma» es una diferencia justificada de soporte o tamaño de pantalla.

---

## 1. Diagnóstico: por qué la interfaz se percibe plana

La percepción del propietario («muy sosa, no veo contrastes de colores») es el punto de
partida. Leyendo el CSS, el XAML y la capa de identidad actual aparecen estas causas
concretas:

| Id | Hallazgo | Dónde se ve | Efecto |
|---|---|---|---|
| D1 | Escalera de superficies casi plana: `--paper` `#07131e` (L≈0,0060), `--surface` `#0c243c` (1,19:1 sobre paper), `--paper-deep` `#0e2a47` (1,29:1), `--surface-deep` `#061019` (1,02:1). | `identidad.css`, `app.css` `:root` | Las tarjetas no se distinguen por tono; solo por un borde `--line` de 1,49:1 sobre `--surface`, que es decorativo. |
| D2 | `--line-strong` se usa como borde uniforme de casi todo (controles, tarjetas, avisos), sin separar «límite de bloque» de «límite de control». | `app.css` (múltiples `border: 1px solid var(--line-strong)`), `Styles.xaml` `Caja` | Todo tiene la misma jerarquía; el ojo no sabe qué es bloque y qué es control. |
| D3 | El acento solo aparece en botones primarios, hover y foco; los recuentos, la página activa, los toggles y los estados no llevan color. | Portada, detalle, catálogo | En una pantalla de datos casi todo es navy y texto claro; no hay marcadores cromáticos que ordenen. |
| D4 | Escala tipográfica comprimida: cuerpo 15 px y pocos pasos intermedios (1 rem, 1,25 rem, `clamp(2rem,6vw,3rem)`); en Android `Label` base 14, botones 11, metadatos 12. | `app.css`, `Styles.xaml`, `CabeceraApp.xaml` | Falta jerarquía de lectura; en Android el texto pequeño pesa más que el título. |
| D5 | Estados pobres: el éxito y el aviso viven casi solo en texto; Android solo tiene `Warning` y además `WarningBright #fef3c7`, que no está en la paleta autorizada; no hay `Ok`, `Info` ni `Neutral`. | `Colors.xaml`, `app.css` | El color de estado no informa a simple vista y web/Android no son equivalentes. |
| D6 | Tarjetas dentro de tarjetas: formularios y listas dentro de `Tarjeta` o `.ficha`, con borde en ambos niveles. | Catálogo, detalle, `Styles.xaml` | Más marcos no dan más estructura; dan ruido y apagan el contraste. |
| D7 | Interacción sin tonos intermedios: la capa común no tiene `surface-hover` ni `surface-selected`; Android usa `Focused` cambiando fondo/borde en vez de un anillo claro; hay contenedores con `overflow: hidden` que pueden recortar el contorno de foco con `outline-offset: 4px`. | `app.css`, `Styles.xaml` | Los elementos pulsables no responden con claridad y el foco se pierde. |
| D8 | La regla de estado «nunca superficie ni borde» deja el color solo en texto o punto diminuto; la regla «no se añaden hex nuevos» no dice cómo declarar tonos nuevos de interacción y la tabla pública de identidad solo lista 7 valores, aunque `identidad.css` ya resuelva `--line`, `--line-strong`, `--surface`, `--surface-deep` y cuatro colores de estado. | Especificación pública `AGENTS.md` §Identidad visual | Cada cliente improvisa: Android copia parte y añade un hex no autorizado; web no tiene tokens de hover/selección. |

**Lo que no causa la sensación de sosa:** los colores base de marca tienen contraste de
sobra (texto `#f8fafc` sobre `#07131e`: 17,91:1; acento sobre fondo: 8,75:1). El problema
no son los tonos, sino su **reparto en roles**, la **pobreza de la escalera de superficies**
y unas reglas de estado que impiden usarlos como señal. Tampoco son la causa el radio 0 ni
la tipografía Avenir: se mantienen.

---

## 2. Revisión de la regla de paleta y contraste

### 2.1 Qué dice hoy la especificación de marca (resumen fiel)

- Paleta de 7 valores: fondo `#07131e`, fondo elevado `#0e2a47`, texto `#f8fafc`,
  secundario `#a3b8c9`, acento `#38bdf8`, acento claro `#7dd3fc`, acento profundo
  `#0369a1`. Un solo tema, oscuro.
- «No se inventa un hex nuevo»: si falta un tono se deriva con `color-mix`; la capa
  pública de identidad ya declara derivados (`--line`, `--line-strong`, `--surface`,
  `--surface-deep`) y cuatro colores de estado para insignias del portfolio
  (`#6ee7b7`, `#fde68a`, `#93c5fd`, `#cbd5e1`).
- «Un solo acento»; el naranja no entra.
- «El color de estado no es superficie»: solo insignia, punto o texto; nunca fondo ni
  borde decorativo.
- Contraste mínimo 4,5:1 en texto normal, 3:1 en texto grande y en borde de control,
  medido sobre el fondo real. Hover, foco y deshabilitado se resuelven con los mismos
  tokens, cambiando tono o borde.
- Forma: radio 0 en tarjetas, formularios, campos y botones; `4px` en etiqueta,
  `999px` en píldora, `50%` en círculo. Sin tarjeta dentro de tarjeta. Sin borde lateral
  de color.
- Tipografía: Avenir y pila del sistema; cuerpo 15 px / 1,8 sobre oscuro; etiqueta 11 px
  en caja alta con interletra; titular con interletra negativa; suelo 11 px, y en móvil
  el mínimo sube a 12 px para lo que no es etiqueta.
- Foco visible 2 px en `--accent` con 4 px de separación, sin transición. Objetivo táctil
  44 px mínimo (botones 48). Un halo radial de acento por vista como máximo.

### 2.2 ¿La regla actual está causando la sensación de sosa? Veredicto

**Sí, en parte, pero no por los colores base sino por las restricciones y las omisiones.**

1. **Omisión operativa.** La tabla pública solo tiene 7 filas; los derivados reales
   (`--line`, `--line-strong`, `--surface`, `--surface-deep`) y la familia de estado
   viven solo en la capa de identidad, no en la especificación que lee quien programa.
   Resultado: Android copió cinco valores, omitió la familia de estado y añadió
   `WarningBright #fef3c7`; web no tiene tokens para hover/selección.
2. **La prohibición absoluta «estado no es superficie»** impide el uso más legible del
   color semántico: un toggle «Leído» encendido, una insignia con fondo teñido o el borde
   de su propio aviso. El color queda en un punto de 8 px o en una palabra, y la pantalla
   se percibe gris por mucha información semántica que tenga.
3. **«No se añade un hex nuevo» sin tabla cerrada** es ambiguo: se permite derivar con
   `color-mix`, pero no hay valores de hover/selección ni de fondo de insignia teñido que
   usar sin «inventar». Hay que convertirlo en «la paleta operativa es cerrada: estos son
   los tokens y sus valores resueltos; los componentes usan tokens, nunca hex literales».
4. **«Un solo acento» no es el problema.** El acento `#38bdf8` ya da 8,75:1 sobre fondo.
   Se mantiene un único acento de marca; no se añade naranja ni segundo acento decorativo.
5. **La escalera de superficies existe pero está incompleta:** faltan `hover` y
   `selected`, y el salto entre niveles es de 1,19–1,29:1. No hay que cambiar la paleta
   base; hay que declarar los dos tonos que faltan y usarlos con reglas de contraste.
6. **Tipografía y forma no son la causa.** La escala tipográfica se amplía por decisión
   de diseño (§3), pero no contradice ninguna regla de marca.

### 2.3 Decisión aprobada

- **Base de marca intacta:** los 7 colores y el tema oscuro único no cambian.
- **Un solo acento de marca** (`--accent`) para acción, selección y foco. **No se añade
  un segundo acento cromático decorativo.**
- **Se amplía la paleta operativa global** con tokens derivados de la base, con valores
  resueltos y ratios calculados: dos superficies de interacción (`--surface-hover`,
  `--surface-selected`), la familia semántica de estado con nombres neutros
  (`--state-ok`, `--state-warn`, `--state-info`, `--state-neutral`), sus fondos teñidos al
  18 % y un velo (`--scrim`). Se conservan los nombres antiguos de estado como alias para
  no romper las páginas de portfolio que ya los usan.
- **Se acota y amplía el uso del color de estado:** puede ser texto, punto, borde de 1 px
  de su propio aviso, fondo de insignia teñido al 18 % y relleno sólido de un control de
  estado con texto `--paper` (todos ≥10:1). Sigue prohibido como fondo de página, sección
  o tarjeta, como adorno y como borde lateral.
- **Regla de frontera:** `--line-strong` solo sobre superficies estáticas (`paper`,
  `surface`, `paper-deep`, `surface-deep`). Sobre `surface-hover` y `surface-selected` el
  borde de control pasa a `--accent`. En `surface-selected` `--line-strong` da 2,55:1 y
  no cumple.
- **Aprobación y dependencia:** aprobado por el propietario e implementado en la capa
  pública de identidad como versión **2.3.0** (`identidad/VERSION`, con alias compatibles
  hacia atrás), verificada con `verificar.py`, `preview.py --check` y sus pruebas, y
  copiada a Comicteca con `SHA256SUMS` comprobado. La etiqueta pública
  `identidad-v2.3.0` quedó publicada en el repositorio de identidad el 28 de diciembre de 2026.

### 2.4 Tokens implementados (capa global `identidad-v2.3.0`)

Valores CSS y valor resuelto en sRGB de 8 bits. Los ratios son **calculados** con WCAG
2.x sobre ese hex; no medidos en render.

#### Base (sin cambios)

| Token CSS | Valor CSS | Resuelto | Rol |
|---|---|---|---|
| `--paper` | `#07131e` | `#07131e` | Fondo de página |
| `--paper-deep` | `#0e2a47` | `#0e2a47` | Superficie elevada de marca (menús, diálogo, cabecera de bloque) |
| `--ink` | `#f8fafc` | `#f8fafc` | Texto principal |
| `--muted` | `#a3b8c9` | `#a3b8c9` | Texto secundario |
| `--accent` | `#38bdf8` | `#38bdf8` | Acento único: acción, enlace, selección, foco |
| `--accent-hover` | `#7dd3fc` | `#7dd3fc` | Hover de enlace y botón primario |
| `--accent-dark` | `#0369a1` | `#0369a1` | Pulsado de botón primario; nunca texto pequeño (3,16:1) |

#### Superficies operativas

| Token CSS | Valor CSS | Resuelto | Rol | Contraste sobre `--paper` |
|---|---|---|---|---|
| `--surface-deep` | `color-mix(in srgb, var(--paper) 82%, #000)` | `#061019` | Hueco, campos, aviso; nunca contenedor de página | 1,02:1 (decorativo, no delimita control) |
| `--surface` | `color-mix(in srgb, var(--paper-deep) 72%, var(--paper))` | `#0c243c` | Tarjeta y panel base | 1,19:1 |
| `--surface-hover` | `color-mix(in srgb, var(--surface) 90%, var(--accent) 10%)` | `#10334f` | Hover de fila, tarjeta pulsable, elemento de menú | 1,43:1 |
| `--surface-selected` | `color-mix(in srgb, var(--surface) 82%, var(--accent) 18%)` | `#14405e` | Página activa, opción seleccionada, fila pendiente | 1,72:1 |

> Las diferencias de luminancia entre superficies son pequeñas por diseño (tema oscuro
> de marca). La separación de bloques la da `--line`; la de controles, `--line-strong` o
> `--accent`; el cambio de tono de hover/selección se acompaña de borde y de texto, nunca
> va solo.

#### Líneas

| Token CSS | Valor CSS | Resuelto | Uso | Ratios calculados |
|---|---|---|---|---|
| `--line` | `color-mix(in srgb, var(--accent) 16%, var(--paper-deep))` | `#154263` | Separador decorativo de 1 px entre bloques o filas | 1,78:1 sobre `paper`; 1,49:1 sobre `surface`; 1,38:1 sobre `paper-deep` |
| `--line-strong` | `color-mix(in srgb, var(--accent) 60%, var(--paper-deep))` | `#2782b1` | Borde de control sobre superficie estática; borde de panel/popover | 4,38:1 sobre `paper`; 3,68:1 sobre `surface`; 3,41:1 sobre `paper-deep`; 4,48:1 sobre `surface-deep` |

**Prohibido:** `--line-strong` sobre `--surface-hover` (3,05:1, al límite) o
`--surface-selected` (2,55:1, no cumple 3:1). En superficies interactivas el borde de
control usa `--accent` (6,10:1 sobre hover; 5,09:1 sobre seleccionado).

#### Estado semántico (familia ya existente en la capa de identidad; se generaliza)

| Semántica | Token | Hex | Alias anterior | Texto sobre `paper` | Sobre `surface` | Sobre `paper-deep` | Sobre `surface-deep` | Relleno sólido con texto `--paper` |
|---|---|---|---|---|---|---|---|---|
| Éxito / leído / aplicado | `--state-ok` | `#6ee7b7` | `--state-valid` | 12,29:1 | 10,33:1 | 9,56:1 | 12,57:1 | 12,29:1 |
| Aviso / error / conflicto pendiente | `--state-warn` | `#fde68a` | `--state-partial` | 15,04:1 | 12,65:1 | 11,70:1 | 15,38:1 | 15,04:1 |
| Información / en curso | `--state-info` | `#93c5fd` | `--state-design` | 10,39:1 | 8,73:1 | 8,08:1 | 10,62:1 | 10,39:1 |
| Neutro / sin conciliar / descartado | `--state-neutral` | `#cbd5e1` | `--state-pending` | 12,62:1 | 10,61:1 | 9,82:1 | 12,90:1 | 12,62:1 |

Fondos teñidos de insignia, siempre
`color-mix(in srgb, var(--state-X) 18%, var(--surface))`:

| Token | Resuelto | Texto del mismo estado sobre su tinte |
|---|---|---|
| `--state-ok-bg` | `#1e4752` | 6,63:1 |
| `--state-warn-bg` | `#37474a` | 7,80:1 |
| `--state-info-bg` | `#24415f` | 5,83:1 |
| `--state-neutral-bg` | `#2e445a` | 6,76:1 |

#### Otros

| Token | Valor | Uso |
|---|---|---|
| `--scrim` | `color-mix(in srgb, var(--surface-deep) 78%, transparent)` → `#c7061019` | Velo de fondo de diálogo y menú superpuesto |
| Alias de estado | `--state-valid: var(--state-ok)`, `--state-partial: var(--state-warn)`, `--state-design: var(--state-info)`, `--state-pending: var(--state-neutral)` | Compatibilidad con el portfolio existente |

#### Matriz de contraste de texto (calculada)

| Fondo | `--ink` | `--muted` | `--accent` | `--accent-hover` |
|---|---|---|---|---|
| `--paper` `#07131e` | 17,91:1 | 9,15:1 | 8,75:1 | 11,24:1 |
| `--surface` `#0c243c` | 15,05:1 | 7,69:1 | 7,35:1 | 9,45:1 |
| `--paper-deep` `#0e2a47` | 13,93:1 | 7,12:1 | 6,80:1 | 8,74:1 |
| `--surface-deep` `#061019` | 18,31:1 | 9,36:1 | 8,94:1 | 11,49:1 |
| `--surface-hover` `#10334f` | 12,48:1 | 6,38:1 | 6,10:1 | 7,83:1 |
| `--surface-selected` `#14405e` | 10,43:1 | 5,33:1 | 5,09:1 | 6,54:1 |

`--accent-dark` como texto sobre `paper` da 3,16:1: prohibido en texto normal; solo se
usa como fondo de botón pulsado con texto `--ink` (5,67:1).

### 2.5 Reglas de uso (lo que sustituye a las frases ambiguas)

| Rol | Permitido | Prohibido |
|---|---|---|
| Superficies | Anidar como máximo dos niveles: `surface` dentro de `paper`; `surface-deep` como hueco o campo dentro de cualquiera; `paper-deep` solo para capas flotantes (menú, diálogo) y cabecera de bloque destacada | Tarjeta dentro de tarjeta con borde doble; usar `surface-deep` como fondo de página o sección |
| Líneas | `--line` separa bloques y filas; `--line-strong` delimita control o borde de capa flotante sobre superficie estática | `--line-strong` sobre `surface-hover` o `surface-selected`; usar `--line` como borde de un campo o botón |
| Acento | Como máximo un elemento relleno de acento por bloque (botón primario, indicador activo de 2 px, foco), más texto o icono de acento si no compite; enlaces con acento en hover | Dos botones primarios en el mismo bloque; acento como adorno sin función (borde lateral, fondo de tarjeta, degradado) |
| Estado semántico | Texto de estado; punto de 8 px; borde de 1 px de su propio aviso; insignia con fondo teñido 18 %; relleno sólido de un control o insignia de estado con texto `--paper`; un solo estado por bloque | Fondo de página, sección o tarjeta; borde lateral de color; dos estados distintos en el mismo bloque; color de estado en un elemento sin estado (un adorno, un botón normal, un icono decorativo) |
| Hover y selección | Cambiar fondo a `surface-hover` o `surface-selected` y, si hay borde, a `--accent`; el texto mantiene ≥4,5:1 (muted sobre seleccionado 5,33:1) | Dejar solo el cambio de tono sin otra señal en controles; usar seleccionado como estado de foco (son señales distintas) |
| Foco | Contorno 2 px `--accent` con `outline-offset: 4px` (web) o borde/anillo 2 px `--accent` con separación equivalente (Android); sin transición; nunca recortado por `overflow: hidden` | `outline: none` sin sustituto; foco mediante solo cambio de color de fondo |
| Deshabilitado | Opacidad 0,55 + atributo nativo o `aria-disabled` + `cursor: not-allowed` (web); estado `Disabled` nativo (Android) | Cambiar a un gris inventado; dejar aspecto pulsable sin señal |
| Contraste | 4,5:1 texto normal y 3:1 texto grande, borde de control, indicador de foco y límites de estado sobre el fondo real | Aprobar un token «en abstracto» sin comprobar el fondo sobre el que se pinta |

### 2.6 (a) Tokens y reglas globales de identidad reutilizables

Esta parte es común a la web personal (`lanuzalorenzo.github.io`), a la biblioteca
técnica y a cualquier superficie de marca; vive en la capa pública `identidad` como
versión **2.3.0** (los componentes globales `ui-*` están en `identidad.css`).

- **Tokens:** los 17 de §2.4 (7 base + 4 superficies + 2 líneas + 4 estados) más los cuatro
  alias antiguos, los cuatro fondos teñidos y `--scrim`. Los valores base y los derivados
  actuales de `identidad.css` no cambian.
- **Tipografía (global):** `--text-label: 11px` caja alta, peso 700–750, interletra
  0,10–0,15em; `--text-meta: 13px`; `--text-body: 15px` / 1,8 sobre oscuro;
  `--text-field: 16px` en campos (evita el zoom automático en iOS y mejora lectura de
  entrada); `--text-title: 20px`; `--text-section: 24px`; `--text-page: clamp(28px, 6vw, 36px)`;
  `--text-display: clamp(40px, 9vw, 56px)`. Interletra negativa creciente con el tamaño
  (de -0,02em a 16–22 px a -0,09em en display). Suelo 11 px; en móvil, mínimo 12 px para
  lo que no es etiqueta (regla ya vigente). Serif itálica de marca solo donde la identidad
  la define (titulares de portada), no en las pantallas de aplicación.
- **Espacio (global):** escala de 4: `4, 8, 12, 16, 24, 32, 48, 64` px. Proximidad antes
  que borde: dos cosas juntas se acercan antes de meterse en una caja.
- **Forma (global):** `--radius-0: 0` para superficies, campos y botones; `--radius-label: 4px`
  para etiquetas; `--radius-pill: 999px` para píldoras e insignias; `--radius-circle: 50%`
  para punto, retrato y control redondo.
- **Interacción (global):** `--target-min: 44px` (botones web 44 px; capa de identidad y Android 48); `--focus-width: 2px`;
  `--focus-offset: 4px`; `--duration-color: 200ms`; `--duration-panel: 240ms`;
  `--ease: cubic-bezier(.2, .7, .2, 1)`; transiciones enumeradas, nunca `transition: all`;
  rama `prefers-reduced-motion: reduce` en todo movimiento.
- **Componentes globales:** botón primario, secundario, discreto (texto), peligro y
  deshabilitado; tarjeta base; campo con etiqueta y error; insignia de estado con fondo
  teñido o solo texto; aviso semántico con borde de estado; diálogo y menú superpuestos;
  foco visible; enlace de salto al contenido; cabecera y pie de identidad. El detalle de
  tamaños y estados está en §4.
- **Lo que NO sube a la capa global:** la semántica de Comicteca (estados «Tengo» y
  «Leído», recuentos por obra y editorial, catálogo, cuarentena, importación CSV,
  sesión local), ni sus pantallas ni sus textos.

### 2.7 (b) Decisiones específicas de Comicteca (web y Android)

| Decisión | Web | Android |
|---|---|---|
| Tarjeta base de colección | `.ficha`: fondo `--surface`, borde 1 px `--line`, padding 16 (20 desde 768) | `Tarjeta`: `Surface` `#0c243c`, `Stroke` `Line` `#154263`, padding 16, `CornerRadius 0` |
| Fila de ficha del detalle | `li.tomo`: fondo `--surface`, borde 1 px `--line`; hover `--surface-hover` con borde `--accent` | `FilaTomo`: `Surface`, `Line`; pulsado `SurfaceHover` con borde `Accent` |
| Toggle «Tengo» encendido | Fondo `--accent`, texto `--paper`, prefijo ✓ (8,75:1) | Fondo `Accent`, texto `Paper`, prefijo ✓ |
| Toggle «Leído» encendido | Fondo `--state-ok`, texto `--paper`, prefijo ✓ (12,29:1) | Fondo `Ok`, texto `Paper`, prefijo ✓ |
| Toggle apagado | Fondo transparente, borde 1 px `--line-strong`, texto `--ink` | Transparente, borde `LineStrong` 1, texto `Ink` |
| Recuentos en tarjeta | Texto semántico plano `Tengo N` en `--accent`, `Leído N` en `--state-ok`, `Sin marcas` y `N en catálogo` en `--muted`, separados por espacio y sin píldora ni borde | Igual con `Accent`, `Ok`, `Muted`, `Meta` en negrita para los estados y sin `Border` |
| Aviso de error | `.aviso.error`: fondo `--surface-deep`, borde 1 px `--state-warn`, punto y etiqueta en `--state-warn`, mensaje `--ink`, `role="alert"`, botón «Reintentar» | `Border` `SurfaceDeep`, `Stroke` `Warning`, etiqueta `Warning`, mensaje `Ink`, botón «Reintentar» |
| Aviso de éxito / info | Mismo patrón con `--state-ok` / `--state-info`, `role="status"` | Igual con `Ok` / `Info` |
| Cuarentena | Insignia «sin conciliar» en `--state-neutral-bg` con texto `--state-neutral` | `NeutralTint` + `Neutral` |
| Página activa de paginación | Fondo `--surface-selected`, borde 1 px `--accent`, texto `--ink`, `aria-current="page"` | Fondo `SurfaceSelected`, borde `Accent`, texto `Ink` |
| Panel de filtros | `#panel-filtros` plano sin caja: escritorio 224 px (`14rem`) a la izquierda desde 1024 con borde derecho 1 px `--line`; móvil con borde inferior; plegable con `button[aria-controls="panel-filtros"]`; `overflow: visible` para no recortar el foco | Panel desplegable bajo el botón «Filtros»; sin `Frame` anidado |
| Diálogo de confirmación / formulario | `<dialog>` nativo; fondo `--paper-deep`, borde 1 px `--line-strong`, scrim `--scrim`, padding 24, ancho máximo 480 | Modal propio en `AbsoluteLayout`/`Grid` sobre la página; fondo `PaperDeep`, borde `LineStrong`, scrim `#c7061019`, sin `DisplayAlert` |
| Menú de cuenta | `<details class="cuenta">` existente; panel `--paper-deep`, borde `--line-strong`; enlaces Catálogo, Cuarentena, Diagnóstico, Privacidad y Cerrar sesión | Menú superpuesto en `CabeceraApp`; mismas entradas; se retiran los botones de navegación de la tarjeta de filtros |
| Base tipográfica Android | — | 15 sp cuerpo; 13 sp metadatos, etiquetas de campo y botones; 12 sp etiqueta de antetítulo, insignia y mínimo informativo; títulos 20/24/28; interletra de etiqueta en caja alta con `CharacterSpacing` 0,8 (botones 0, a medir en dispositivo) |
| Halo | Máximo uno por vista; solo en la entrada de acceso (`Acceso`) si se quiere, nunca en pantallas de datos | Sin halo |
| Privacidad | Página `/privacidad` existente | `PrivacidadPage` nueva con el mismo texto y accesible desde el menú |

### 2.8 Qué parte de la especificación anterior quedó obsoleta

| Ámbito | Texto o regla vigente | Sustitución si se aprueba | Quién lo cambia |
|---|---|---|---|
| Público: `AGENTS.md` §Identidad visual, tabla de 7 valores y frase «no se añaden hex nuevos» | Tabla de 7 filas; solo se nombran los colores base | Tabla cerrada de §2.4 (17 tokens + alias + tintes) o referencia a la etiqueta pública `identidad-v2.3.0` fijada a versión; «los componentes usan tokens, nunca hex literales; los derivados son los de la tabla» | Comicteca; hecho en local con la versión 2.3.0 y la etiqueta pública `identidad-v2.3.0` publicada |
| Público: `AGENTS.md` §Identidad visual, «Un único acento. El color de estado no se usa como superficie ni como adorno.» | Prohibición absoluta | «Un único acento de marca para acción, selección y foco. La familia semántica de estado solo comunica estado: texto, punto, borde de su aviso, insignia teñida al 18 % o relleno sólido de control de estado con texto `--paper`; nunca fondo de página, sección o tarjeta ni adorno, ni borde lateral» | Comicteca |
| Público: `AGENTS.md` §Identidad visual, «el pie web copia la versión fijada» | Versión 1.3.0 | Subido a `2.3.0` con copia, `SHA256SUMS` regenerado y huellas verificadas; el CI comprueba las huellas | Propietario/publicación de identidad + Comicteca |
| Público: `AGENTS.md` §Interfaz | Remite a la identidad y a `docs/` para la especificación de pantalla | Añade: «La especificación de pantalla y componentes vive en `DESIGN.md`»; las reglas de ambos clientes en el mismo lote no cambian | Comicteca |
| Global: capa pública `identidad` anterior a 2.3.0 (`identidad.css` y piezas) | 7 base + `--line`, `--line-strong`, `--surface`, `--surface-deep` + 4 estados solo para insignias | Añade `--surface-hover`, `--surface-selected`, `--state-*-bg`, `--scrim`, nombres `--state-ok/warn/info/neutral` con alias de los antiguos, tokens de tipografía/espacio/forma/interacción de §2.6; sube versión y regenera huellas. El paquete viejo sigue funcionando por los alias | Hecho en el repositorio de identidad; etiqueta `identidad-v2.3.0` publicada el 28 de diciembre de 2026 |
| Global: regla de marca compartida sobre paleta y color de estados | «No se inventa un hex nuevo»; estados «nunca superficie ni borde»; «un solo acento»; «no se añade un segundo acento por comodidad»; «sin borde lateral de color» | Se mantiene «un solo acento», «sin segundo acento decorativo», «sin borde lateral de color», «sin radio en tarjetas»; se matiza «no se inventa un hex» a «paleta cerrada por tabla» y «estado no es superficie» a los usos acotados de §2.5. Las páginas de portfolio pueden usar insignias teñidas sin perder los alias | Propietario de la especificación de marca |
| Global: regla de tipografía y forma | Cuerpo 15/1,8, etiqueta 11, radio 4/999/50, foco 2/4, táctil 44 | Sin cambios de fondo; se añaden los pasos tipográficos de §2.6 y `--text-field: 16px`; el suelo 11/12 y el radio se mantienen | Propietario de la especificación de marca + capa pública |
| Android: `src/Comicteca.App/Resources/Styles/Colors.xaml` | `WarningBright #fef3c7`; sin `Ok`, `Info`, `Neutral`, sin `SurfaceHover`/`SurfaceSelected`, sin tintes ni scrim | Se retira `WarningBright` (hex no autorizado); se añaden `SurfaceHover #10334f`, `SurfaceSelected #14405e`, `Ok #6ee7b7`, `Info #93c5fd`, `Neutral #cbd5e1`, `OkTint #1e4752`, `WarningTint #37474a`, `InfoTint #24415f`, `NeutralTint #2e445a`, `Scrim #c7061019`; claves base sin cambio | Comicteca |
| Comicteca: `DESIGN.md` | No existía | Este documento sustituye cualquier tabla de tokens de un borrador previo | Comicteca |
| Si no se aprueba | — | Se mantiene la paleta y las reglas actuales; se implementa solo lo que no requiere tokens nuevos (jerarquía, estados, foco, menú Android, retirada de `WarningBright` como corrección de deuda) y §2 queda **Pendiente** | Propietario |

**Lo que sigue vigente sin cambios:** los 7 colores base, el tema oscuro único, el acento
único, los mínimos de contraste, el suelo de 11 px (12 en móvil no etiqueta), el objetivo
táctil 44/48, el foco 2 px con 4 px de separación y sin transición, el radio 0 en
tarjetas/campos/botones, el radio 4/999/50 en lo pequeño, un halo por vista, ninguna
sombra difusa de color, y toda la identidad de piezas gráficas (marca, iconos, badges de
README, tarjeta, OG, escritorio), que no se toca.

### 2.9 Texto público de identidad (ya aplicado en `AGENTS.md`)

En `AGENTS.md`, §Identidad visual, se sustituyó la tabla de 7 filas y la frase «no se
añaden hex nuevos» por:

> Un solo tema, oscuro. La paleta operativa es cerrada y se publica en la capa de
> identidad fijada a versión (`identidad-v2.3.0`); los componentes usan esos tokens, nunca
> hex literales. Base de marca sin cambios: fondo `#07131e`, superficie de marca
> `#0e2a47`, texto `#f8fafc`, texto secundario `#a3b8c9`, acento `#38bdf8`, acento hover
> `#7dd3fc`, acento profundo `#0369a1`. Superficies operativas: hundida `#061019`,
> tarjeta `#0c243c`, hover `#10334f`, seleccionada `#14405e`. Líneas: separador `#154263`
> y borde de control `#2782b1`, que solo se usa sobre superficie estática; sobre hover o
> seleccionada el borde es `--accent`. Un único acento de marca para acción, selección y
> foco; no hay segundo acento decorativo. La familia semántica de estado
> (`#6ee7b7` éxito, `#fde68a` aviso/error, `#93c5fd` información, `#cbd5e1` neutro) solo
> comunica estado: texto, punto, borde de 1 px de su propio aviso, insignia con fondo
> teñido al 18 % o relleno sólido de un control de estado con texto `#07131e`; nunca
> fondo de página, sección o tarjeta ni adorno, ni borde lateral. Contraste mínimo 4,5:1
> en texto y 3:1 en borde de control, foco e indicador, medido sobre el fondo real.
> Hover, foco y deshabilitado se resuelven con los mismos tokens cambiando tono o borde.
> El detalle de componentes y pantallas vive en `DESIGN.md`.

Y en el pie web: la frase de versión corresponde al paquete copiado; hoy `identidad`
2.3.0 fue copiada y verificada por huellas en local, y la etiqueta pública
`identidad-v2.3.0` está publicada desde el 28 de diciembre de 2026. No se cita ningún documento ni
repositorio privado.

### 2.10 Criterios de aceptación de esta revisión

- La tabla cerrada está en la especificación pública de Comicteca y en la capa de
  identidad versionada, con valores CSS y XAML equivalentes.
- No hay hex literales en `app.css` fuera del bloque `:root` ni en `Styles.xaml` fuera de
  `Colors.xaml` (o de su equivalente de recursos).
- Los ratios de §2.4 se recalculan sobre los valores finales y se comprueba al menos una
  muestra renderizada por tipo (texto sobre cada superficie, borde de control, insignia
  teñida, toggle encendido, aviso).
- `--line-strong` no aparece sobre hover/seleccionado en ninguna pantalla.
- `WarningBright` desaparece y Android tiene las mismas claves semánticas que web.
- Las pruebas e2e de selectores y textos siguen en verde o se actualizan en el mismo
  lote; la capa `wwwroot/identidad` mantiene sus huellas o se sube de versión de forma
  coordinada.
- Nada de esto se marca Validado sin captura o medición real: la medición web y la
e2e están hechas; Android sigue **Parcial** por falta de captura real y revisión visual
en dispositivo.

---

## 3. Sistema visual y tokens

### 3.1 Bloque `:root` de la capa de identidad 2.3.0 (`identidad/identidad.css`)

El bloque completo vive en `src/Comicteca.Web/wwwroot/identidad/identidad.css`, que se
sincroniza desde el paquete y se verifica por `SHA256SUMS`; `app.css` solo añade
`--margen` y `--header-h` en su propio `:root` para el marco de Comicteca.

```css
:root {
    color-scheme: dark;

    /* Base de marca (sin cambios) */
    --paper: #07131e;
    --paper-deep: #0e2a47;
    --ink: #f8fafc;
    --muted: #a3b8c9;
    --accent: #38bdf8;
    --accent-hover: #7dd3fc;
    --accent-dark: #0369a1;

    /* Superficies operativas */
    --surface-deep: color-mix(in srgb, var(--paper) 82%, #000);          /* #061019 */
    --surface: color-mix(in srgb, var(--paper-deep) 72%, var(--paper));  /* #0c243c */
    --surface-hover: color-mix(in srgb, var(--surface) 90%, var(--accent) 10%);    /* #10334f */
    --surface-selected: color-mix(in srgb, var(--surface) 82%, var(--accent) 18%); /* #14405e */

    /* Líneas */
    --line: color-mix(in srgb, var(--accent) 16%, var(--paper-deep));    /* #154263 */
    --line-strong: color-mix(in srgb, var(--accent) 60%, var(--paper-deep)); /* #2782b1 */

    /* Estado semántico y alias de la capa anterior */
    --state-ok: #6ee7b7;
    --state-warn: #fde68a;
    --state-info: #93c5fd;
    --state-neutral: #cbd5e1;
    --state-valid: var(--state-ok);
    --state-partial: var(--state-warn);
    --state-design: var(--state-info);
    --state-pending: var(--state-neutral);
    --state-ok-bg: color-mix(in srgb, var(--state-ok) 18%, var(--surface));
    --state-warn-bg: color-mix(in srgb, var(--state-warn) 18%, var(--surface));
    --state-info-bg: color-mix(in srgb, var(--state-info) 18%, var(--surface));
    --state-neutral-bg: color-mix(in srgb, var(--state-neutral) 18%, var(--surface));
    --scrim: color-mix(in srgb, var(--surface-deep) 78%, transparent);

    /* Tipografía */
    --sans: "Avenir Next", Avenir, "Segoe UI", sans-serif;
    --serif: Georgia, "Times New Roman", serif;
    --text-label: 11px;
    --text-meta: 13px;
    --text-body: 15px;
    --text-field: 16px;
    --text-title: 20px;
    --text-section: 24px;
    --text-page: clamp(28px, 6vw, 36px);
    --text-display: clamp(40px, 9vw, 56px);

    /* Espacio (escala de 4) */
    --space-1: 4px;
    --space-2: 8px;
    --space-3: 12px;
    --space-4: 16px;
    --space-5: 24px;
    --space-6: 32px;
    --space-7: 48px;
    --space-8: 64px;

    /* Forma */
    --radius-0: 0;
    --radius-label: 4px;
    --radius-pill: 999px;
    --radius-circle: 50%;

    /* Interacción */
    --target-min: 44px;
    --target-action: 48px;
    --focus-width: 2px;
    --focus-offset: 4px;
    --duration-color: 200ms;
    --duration-panel: 240ms;
    --ease: cubic-bezier(.2, .7, .2, 1);

    /* Sombra heredada de la capa de identidad para menús flotantes */
    --shadow-core: #020a12aa;
}
```

### 3.2 Escala tipográfica común

| Rol | Web | Android | Peso / interletra | Dónde |
|---|---|---|---|---|
| Etiqueta | 11 px (mínimo), caja alta | 12 sp, caja alta | 700–750; 0,10–0,15em (Android vía `CharacterSpacing`, a verificar) | Antetítulos, insignias, etiquetas de aviso |
| Metadato | 13 px | 13 sp | 400–700; 0 | Editorial, etiquetas de campo, botones de acción, ayudas, pie, contadores secundarios |
| Cuerpo | 15 px / 1,8 | 15 sp / 1,6 (platform: línea más corta en móvil) | 400 | Párrafos, filas, formularios |
| Campo | 16 px | 16 sp | 400 | Texto introducido en inputs, textarea, select |
| Título de tarjeta | 20 px / 1,25 | 18–20 sp | 750; -0,02em | `.ficha .titulo`, títulos de bloque |
| Título de sección | 24 px / 1,2 | 22–24 sp | 750; -0,03em | `h2` de bloques y paneles |
| Título de página | `clamp(28px, 6vw, 36px)` / 1,05 | 28 sp | 760; -0,05em | `h1` de cada pantalla |
| Display | `clamp(40px, 9vw, 56px)` / 1 | 36–40 sp | 760; -0,06em | Solo entrada de sesión y 404 |

- Prohibido bajar de 11 px en web o 12 sp en Android para texto que informa (en Android,
  las etiquetas en caja alta se quedan en 12 sp; el mínimo no baja de 11 sp en ningún caso).
- Botones de acción, etiquetas de campo y metadatos de tarjeta van en caja baja a 13 px
  (Android 13 sp) con peso 650–700 y sin interletra: la caja alta se reserva para
  antetítulos e insignias.
- Línea de párrafo entre 45 y 75 caracteres: `max-width: 65ch` en vacíos y avisos
  (`.vacio p`, `.biblioteca-falta p`) y 68ch en prosa larga (`.texto-largo`,
  `.biblioteca-ayuda`); en móvil, ancho completo con el margen de página.
- Números tabulares (`font-variant-numeric: tabular-nums` en web) en recuentos y paginación.
- En Android la familia es la sans del sistema (Avenir no existe en el dispositivo); se
  declara diferencia de plataforma, no de jerarquía.

### 3.3 Espacio, forma, foco, movimiento, objetivo táctil

- Espacio: escala de 4. Relleno mínimo de tarjeta 16; entre grupos 24; relleno de sección
  en móvil 32; entre bloques 48; entre secciones 64–96.
- Forma: radio 0 en tarjetas, paneles, campos, botones, filas y diálogo; 4 px solo en
  etiqueta pequeña que no es píldora; 999 px en insignias y píldoras; 50 % en punto,
  avatar circular y botón redondo de icono. Sin borde lateral de color.
- Foco web: `:focus-visible { outline: 2px solid var(--accent); outline-offset: 4px; }`,
  sin transición. Ningún contenedor con controles usa `overflow: hidden` si el contorno
  de 4 px puede caer fuera: `overflow: visible` o `clip` con relleno interior suficiente.
- Foco Android: borde/anillo de 2 px en `Accent` con separación equivalente (relleno
  interior de 2 dp o borde exterior); se ve en teclado y D-pad; en táctil no se pinta
  contorno tras tocar, pero el estado pulsado es visible.
- Movimiento: transiciones de color 200 ms y de panel/diálogo 240 ms con `--ease`; solo
  `opacity` y `color`/`background-color`/`border-color`/`transform` enumerados; nada de
  `transition: all`; el cargador (`.cargador`) gira con `animation: cargador-giro .8s
  linear infinite` y se detiene con `prefers-reduced-motion: reduce` (en Android, sin
  animación si el sistema la desactiva; el esqueleto estático no anima).
- Objetivo táctil: mínimo 44×44 px/dp; botones de acción 44 en web y 48 en Android,
  toggles 48; botón de icono
  44 (web) / 48 (Android); separación mínima entre objetivos contiguos 8 px/dp.
- Desbordamiento horizontal: `overflow-x: clip` en `html` y `body` (nunca `hidden`);
  comprobar a 320 px sin recortar foco ni texto.

### 3.4 `Colors.xaml` implementado (Android)

Claves finales; se elimina `WarningBright`:

```xml
<Color x:Key="Paper">#07131e</Color>
<Color x:Key="PaperDeep">#0e2a47</Color>
<Color x:Key="Surface">#0c243c</Color>
<Color x:Key="SurfaceDeep">#061019</Color>
<Color x:Key="SurfaceHover">#10334f</Color>
<Color x:Key="SurfaceSelected">#14405e</Color>
<Color x:Key="Ink">#f8fafc</Color>
<Color x:Key="Muted">#a3b8c9</Color>
<Color x:Key="Accent">#38bdf8</Color>
<Color x:Key="AccentHover">#7dd3fc</Color>
<Color x:Key="AccentDark">#0369a1</Color>
<Color x:Key="Line">#154263</Color>
<Color x:Key="LineStrong">#2782b1</Color>
<Color x:Key="Ok">#6ee7b7</Color>
<Color x:Key="Warning">#fde68a</Color>
<Color x:Key="Info">#93c5fd</Color>
<Color x:Key="Neutral">#cbd5e1</Color>
<Color x:Key="OkTint">#1e4752</Color>
<Color x:Key="WarningTint">#37474a</Color>
<Color x:Key="InfoTint">#24415f</Color>
<Color x:Key="NeutralTint">#2e445a</Color>
<Color x:Key="Scrim">#c7061019</Color>
```

Los nombres `Warning`, `Accent`, `Line`, `LineStrong`, `Surface` se conservan para no
romper enlaces existentes en XAML; el valor de `SurfaceHover`/`SurfaceSelected` sustituye
a cualquier valor previo del borrador.

---

## 4. Componentes (especificación común con notas de plataforma)

Cada componente define propósito, estructura, tokens, tamaños, estados, foco y teclado,
objetivo táctil y copy. Web y Android comparten tokens; las medidas se dan en px (web) o
dp/sp (Android).

### 4.1 Cabecera y menú de cuenta

- **Propósito:** marca a la izquierda, cuenta a la derecha; sin navegación horizontal.
- **Web:** `header.cabecera` sticky; alto 64 a <768 y 78 desde 768; fondo
  `color-mix(in srgb, var(--paper) 92%, transparent)` con `backdrop-filter: blur(14px)`,
  borde inferior 1 px `--line`. Marca: logo 40 + «Comicteca» 20 px, peso 760,
  interletra -0,04em, área pulsable ≥44. Cuenta: `<details class="cuenta">` con
  `summary` de 44 px mínimo, texto `--muted` 13 px, flecha decorativa; abierto, el panel
  `--paper-deep`, borde 1 px `--line-strong`, padding 12, ancho mínimo 12rem y máximo
  `min(18rem, calc(100vw - 32px))`; etiqueta «Sesión iniciada como» en 11 px caja alta
  `--muted`; nombre en `--ink` 15 px con corte por puntos suspensivos; enlaces y «Cerrar
  sesión» con altura mínima 44, texto 15 px `--ink`, hover `--surface-hover` y texto
  `--accent-hover`; separador 1 px `--line` antes de «Cerrar sesión». Cierre con Esc y
  clic fuera (JS mínimo), devolución del foco al `summary`.
- **Android (`CabeceraApp`):** fila marca 40 + nombre 20 sp y a la derecha botón de cuenta
  de 44×44 mínimo con nombre truncado a 12 sp; al pulsar, panel superpuesto `PaperDeep`
  con borde `LineStrong` 1 y scrim `Scrim`; mismo orden de entradas: Catálogo, Cuarentena,
  Diagnóstico, Privacidad y «Cerrar sesión» separada por `Line`; cada entrada 48 dp de
  alto, 15 sp `Ink`, pulsado `SurfaceHover`. Sin botones de navegación dentro de la
  tarjeta de filtros. El error o aviso de sesión va debajo como etiqueta 13 sp `Warning`
  o `Info`, nunca en 11.
- **Copy:** «Cuenta de <nombre>» como nombre accesible del botón; «Cerrar sesión»;
  entradas con el nombre exacto de la pantalla.

### 4.2 Pie (web)

- Se mantiene el de la capa de identidad (marca, «Volver arriba», copyright, «Aplicación
  personal»); no se edita `wwwroot/identidad/*`. Enlaces con foco visible y objetivo 44.
  En ≤640 px pasa a dos columnas `auto 1fr` y el copyright ocupa la fila completa; a 320
  mide 107 px de alto y 305 px de ancho sin desbordar ni partir palabras (medido). En
  Android no hay pie.

### 4.3 Cabecera de página

- **Estructura:** antetítulo opcional (etiqueta 11 px caja alta `--muted` o `--accent` si
  es el único acento del bloque), `h1` con `--text-page`, entradilla opcional 17 px
  `--muted` máximo 65ch. Arriba 24–32 px; debajo del titular, 8–12 px antes de su
  contenido y 24 antes del bloque siguiente.
- **Android:** título 28 sp, entradilla 15 sp `Muted`, sin antetítulo si no aporta; mismo
  orden.

### 4.4 Botones

| Variante | Fondo | Texto | Borde | Hover / pulsado | Cuándo |
|---|---|---|---|---|---|
| Primario | `--accent` | `--paper` (8,75:1) | igual al fondo | Hover `--accent-hover` con texto `--paper` (11,24:1); pulsado `--accent-dark` con texto `--ink` (5,67:1) | Acción principal única del bloque |
| Secundario | transparente | `--ink` | 1 px `--line-strong` | Hover `--surface-hover` y borde `--accent`; pulsado `--surface-selected` y borde `--accent` | Acción alternativa, «Escanear código», «Reintentar», «Cancelar» |
| Discreto (texto) | transparente | `--ink` o `--accent` | ninguno | Hover texto `--accent-hover`, fondo `--surface-hover` | Acciones terciarias, enlaces de navegación |
| Peligro | transparente | `--state-warn` | 1 px `--line-strong` (no borde de estado) | Hover fondo `--state-warn-bg` y borde `--state-warn` (texto warn sobre tinte 7,80:1); pulsado igual | «Dar de baja», «Descartar conflicto» |
| Icono | transparente | `--ink` | 1 px `--line-strong` | Hover `--surface-hover` y borde `--accent` | 44×44; solo con nombre accesible |

- Tamaño: alto mínimo 44 en web (48 en Android), padding horizontal 16 en web y 12 a
  320 px, texto de botón 13 px web caja baja peso 650 sin interletra ni mayúsculas;
  Android 13 sp
  peso negrita, `MinimumHeightRequest` 48, `CornerRadius` 0, padding `16,0`. La etiqueta
  de un botón principal no se parte en dos líneas de 320 a 1440 px: si no cabe, se acorta
  el texto. En 320 px, fila de dos botones a ancho completo con `gap: 8px`.
- Deshabilitado: opacidad 0,55 + atributo nativo/`aria-disabled` + `cursor: not-allowed`
  (web); `IsEnabled=false` y estado `Disabled` con opacidad 0,55 (Android).
- Foco: 2 px `--accent`, offset 4 web; anillo/borde 2 px `--accent` en Android. La
  transición de color nunca anima el foco.
- Sin transformaciones de elevación ni sombras; sin rebote.
- **Copy:** el botón dice lo que pasa al pulsar: «Buscar», «Buscar en el catálogo»,
  «Escanear código», «Filtros», «Aplicar filtros», «Limpiar filtros», «Quitar filtros»,
  «Reintentar», «Guardar cambios», «Crear ficha», «Editar ficha», «Dar de baja»,
  «Importar CSV», «Entrar», «Cancelar», «Cerrar sesión», «Volver a iniciar sesión».

### 4.5 Campos y formularios

- **Estructura:** etiqueta encima en 13 px web / 13 sp Android, caja baja, `--muted`,
  peso 500, sin interletra ni mayúsculas; campo,
  ayuda opcional 13 px `--muted`, error debajo 13 px `--state-warn` con rol de alerta y
  asociado por `aria-describedby`/`SemanticProperties`. El buscador compacto por código
  usa etiqueta solo para lector de pantalla (`.sr-only`, texto «Buscar por EAN/ISBN») y
  placeholder visible.
- **Campo web:** alto mínimo 44, padding `0 12px`, fondo `--surface-deep`, borde 1 px
  `--line-strong`, texto 16 px `--ink`, placeholder `--muted` (4,5:1 sobre
  `--surface-deep`: 9,36:1), sin radio. Hover borde `--accent`; foco borde `--accent` y
  contorno 2 px `--accent` con offset 2–4; error borde `--state-warn` y mensaje debajo;
  deshabilitado opacidad 0,55 y fondo `--surface` sin borde fuerte.
- **Campo Android:** `Entry` con `HeightRequest`/`MinimumHeightRequest` 48, fondo
  `SurfaceDeep`, borde `LineStrong` 1 en `Border` envolvente o `Caja`, texto 16 sp `Ink`,
  placeholder `Muted`, foco borde 2 `Accent`; sin radio. `Editor` (textarea) mínimo 96
  dp de alto, padding 12, mismo patrón.
- **Agrupación:** formulario dentro de un panel `--paper-deep` o `--surface`, nunca
  tarjeta dentro de tarjeta; separación entre campos 16, entre grupos 24; botones al pie
  alineados a la izquierda en móvil y a la derecha desde 768.
- **Buscador por código (`form.busqueda-codigo`):** visible de entrada en «Mi colección» y
  Catálogo, fuera de filtros, compacto y sin caja exterior ni etiqueta visible: el
  `placeholder` dice «Buscar por EAN/ISBN» y la etiqueta accesible es `.sr-only` con el
  mismo texto. Estructura: campo, botón primario «Buscar» en la portada y «Buscar en el
  catálogo» en el Catálogo (constante `Mensajes.Buscar`, selector conservado por la e2e),
  botón secundario «Escanear código» que abre el lector local; el lector activo se puede
  cancelar con «Cancelar». En la portada el buscador comparte fila `.barra-coleccion` con
  las acciones «Filtros» y «Catálogo» (a la derecha desde escritorio). En móvil el campo
  ocupa la fila completa y los dos botones comparten dos columnas iguales; desde 48rem
  (768 px) la rejilla es `1fr auto auto` con los botones a su ancho natural. El texto
  «Escanear
  código» no se parte (una línea a 320 y 375, medido). A ≤520 px el botón del Catálogo
  muestra «Buscar» y conserva `aria-label` «Buscar en el catálogo». Al denegar permiso o fallar la
  lectura, aviso de error inmediatamente debajo con el selector `.busqueda-codigo +
  .aviso.error` en la portada (en el Catálogo el error se muestra dentro del mismo
  `.campo`), texto que explica el fallo y que se puede seguir tecleando el código. En el
  Catálogo el campo es `#biblioteca-codigo`. Nunca crea fichas ni tomos.
- **Filtros del Catálogo (`form.biblioteca-filtros`):** formulario separado del buscador
  por código, con título, colección, editorial y número (sin campo de código), rejilla de
  1 columna en móvil, 2 desde 768 y 4 desde 1024; botones «Aplicar filtros»
  (`Mensajes.AplicarFiltros`) y «Limpiar filtros». El vacío por filtro ofrece «Quitar
  filtros» para no duplicar el nombre accesible del botón del panel.
- **Filtros de «Mi colección» (`#panel-filtros`):** texto y editorial con recarga
  inmediata al cambiar, botón «Filtros»/«Ocultar filtros» (`aria-expanded`) y «Limpiar
  filtros» solo con filtros activos; el vacío por filtro ofrece «Quitar filtros».
- **Ayuda de teclado web:** Enter envía el formulario; Esc cierra menú/diálogo; el orden
  de Tab sigue el orden de lectura; el foco inicial de un diálogo de confirmación va al
  botón no destructivo.

### 4.6 Toggles independientes «Tengo» y «Leído»

- **Propósito:** marcar de forma independiente la posesión y la lectura de una ficha de
  catálogo asociada a la cuenta; «Leído» sin «Tengo» es válido; quitar ambas elimina la
  asociación sin diálogo (acción reversible).
- **Tamaño y colocación:** botones de 48 px de alto, ancho mínimo 104 (web) / 112 dp
  (Android), padding horizontal 16, gap 8, texto 13 px / 13 sp (no la etiqueta de 11 px
  de los botones de acción, para que el estado se lea como dato); en 320–375 px ocupan
  dos columnas iguales a
  ancho completo de la fila; desde 768 van a la derecha de la información de la ficha.
- **Estados:**
  - Apagado: fondo transparente, borde 1 px `--line-strong`, texto `--ink`, sin prefijo.
  - Hover (web): fondo `--surface-hover`, borde `--accent`, texto `--ink`.
  - Pulsado: fondo `--surface-selected`, borde `--accent`.
  - Encendido «Tengo»: fondo `--accent`, borde `--accent`, texto `--paper`, prefijo
    visible «✓» (8,75:1). El prefijo se inserta en un `<span aria-hidden="true">` para no
    ensuciar el nombre accesible.
  - Encendido «Leído»: fondo `--state-ok`, borde `--state-ok`, texto `--paper`, prefijo
    «✓» (12,29:1). Es el único uso de relleno sólido de estado en la colección y está
    justificado por semántica: lectura = éxito o completado.
  - Foco: 2 px `--accent` con offset 4 (web); anillo 2 px `Accent` (Android).
  - Deshabilitado mientras guarda: opacidad 0,55 y `aria-busy`/`IsEnabled=false`; no se
    pierde el estado visual previo; si falla la petición, se revierte al estado anterior
    y se muestra aviso de error con «Reintentar» en la fila.
- **Accesibilidad:** `type="button"`, `aria-pressed="true|false"`, nombre exacto «Tengo»
  y «Leído» (sin cambiar el texto por ✓), `aria-label` opcional con contexto «Tengo,
  <título>». Android: `SemanticProperties.Description` con estado incluido, sin `CheckBox`.
- **Feedback de éxito:** región `role="status"` (`aria-live="polite"`) con texto breve
  13 px `--muted`: «Tengo actualizado» / «Leído actualizado»; no se usa toast flotante.

### 4.7 Insignias y recuentos

- **Insignia de estado:** altura mínima 24, padding `0 10px`, radio 999, etiqueta 11 px
  web / 12 sp Android, caja alta, peso 700, interletra 0,08em; fondo `--state-*-bg`,
  borde 1 px del mismo estado (contraste texto ≥5,83:1 y borde ≥3:1), texto del estado.
  Variante sin fondo (solo texto y punto de 8 px) para metadatos densos.
- **Insignia de recuento:** los recuentos de tarjeta, cabecera y detalle van como texto
  semántico plano de 13 px, tabular, separado por espacios y sin píldora, fondo ni borde:
  «Tengo N» en `--accent` peso 600–650, «Leído N» en `--state-ok` peso 600–650, «Sin
  marcas» y «N en catálogo» en `--muted`. La insignia con píldora y borde queda para los
  estados (`sin conciliar`, conflicto) y para etiquetas que necesitan contorno.
- **Un solo estado por bloque:** no se mezclan dos insignias de estado distintas en la
  misma tarjeta o fila salvo que representen campos distintos (conflicto y fuente).
- **Android:** `Border` con `StrokeShape` de píldora para insignia; para etiqueta
  rectangular `CornerRadius 4`; no se redondean tarjetas.

### 4.8 Tarjeta de colección (`.ficha`)

- **Estructura:** `article.ficha` con cabecera (título 20 px peso 750 `--ink` + editorial
  13 px caja baja `--muted` con selector `.ficha .editorial`, peso 500, sin interletra ni
  mayúsculas), fila `.recuentos-grupo` de recuentos planos (`Tengo N`, `Leído N`, `Sin
  marcas`, `N en catálogo`) y pie
  opcional con enlace «Ver ficha». Sin insignias decorativas ni píldora `.tomos`.
- **Superficie:** fondo `--surface`, borde 1 px `--line` (no `--line-strong`), padding 16
  (20 desde 768), sin radio, sin sombra. Hover si la tarjeta entera es pulsable: fondo
  `--surface-hover` y borde `--accent`; si solo el título es enlace, la tarjeta no cambia
  de fondo y el enlace cambia a `--accent-hover`.
- **Foco dentro:** outline 2 px `--accent` offset 4; la tarjeta no tiene `overflow: hidden`
  que lo recorte.
- **Android:** `Border` con `Surface`, `Stroke` `Line`, padding 16; pulsado
  `SurfaceHover` con borde `Accent`; sin `Frame` dentro de `Frame`.
- **Selector e2e:** `.ficha`, `.ficha .titulo` se conservan.

### 4.9 Avisos (`.aviso`, `.aviso.error`, éxito, información)

- **Estructura:** bloque con fondo `--surface-deep`, borde 1 px del color semántico
  (`--state-warn` para error, `--state-ok` para éxito, `--state-info` para información,
  `--state-neutral` para neutro), padding 12–16, radio 0; fila superior con punto de 8 px
  y etiqueta 11 px caja alta del color semántico («Error», «Aviso», «Hecho», «Información»);
  mensaje en `--ink` 15 px; debajo o a la derecha, acción opcional («Reintentar»,
  «Descartar», «Volver a iniciar sesión»). Sin borde lateral grueso.
- **Contraste:** texto de estado sobre `surface-deep` ≥10,6:1; borde de estado sobre
  `surface-deep` ≥10,6:1 (supera 3:1); mensaje `--ink` 18,31:1. El requisito de 4,5:1 se
  cumple en todos los roles.
- **Semántica:** error `role="alert"`; éxito e información `role="status"`; en Android
  `SemanticProperties.Description` con el prefijo del tipo de aviso.
- **Selectores e2e:** se conservan `.aviso.error` y la relación
  `.busqueda-codigo + .aviso.error`.
- **Error con reintento:** el aviso incluye botón secundario «Reintentar» que repite la
  última lectura; mientras reintenta, `aria-busy="true"` y el botón se deshabilita; si
  falla otra vez, se mantiene el aviso y no se duplica.

### 4.10 Carga (`.estado-carga`)

- **Web:** estado breve en línea compuesto por un cargador circular `.cargador` (anillo
  de 1rem, borde 2 px `--line-strong` con el tramo superior `--accent`, círculo de 50 %,
  giro de 0,8 s lineal infinito, `aria-hidden="true"`) y un texto que dice qué se espera:
  «Cargando tu colección…», «Cargando la obra…», «Cargando el catálogo…», «Actualizando
  la colección…», «Actualizando el catálogo…». Va sobre `.estado-carga` (o
  `.aviso.estado-carga`) con `role="status"` y `aria-live="polite"`, en `--muted` a
  13 px; vacío no ocupa espacio. No se usan esqueletos en web: durante la actualización la
  lista conserva su contenido con `aria-busy="true"` en el contenedor y la paginación, y
  los botones que disparan la petición se deshabilitan.
- **Movimiento reducido:** con `prefers-reduced-motion: reduce` el cargador detiene la
  animación (`animation: none`) y se ve como anillo estático; las transiciones de color
  pasan a `none`.
- **Android:** las pantallas de datos (`InicioPage`, `ObraPage`, `BibliotecaPage`,
  `CuarentenaPage`) usan en la carga inicial bloques estáticos `Esqueleto` (`BoxView` de
  `SurfaceHover`, sin animación) como reserva de estructura, y las acciones en curso
  (búsqueda y actualización) usan `ActivityIndicator` junto a su texto. Sigue sin
  captura real por `FLAG_SECURE` y se mantiene **Parcial**.
- Se conserva `.estado-carga` y `.aviso.estado-carga` para e2e.

### 4.11 Vacío (`.vacio`)

- **Estructura implementada:** bloque `.vacio` alineado a la izquierda (`display: grid;
  justify-items: start`), fondo `--surface`, borde 1 px `--line`, sin radio ni tarjeta
  anidada, `gap: 12`, padding 32 en móvil y 48 desde 768, `overflow-wrap: anywhere`.
  Contiene:
  - `.vacio-etiqueta`: etiqueta 11 px caja alta, peso 750, interletra 0,14em, `--muted`.
  - `.vacio-titulo`: título 20 px, peso 750, interletra -0,02em, `--ink`.
  - Un párrafo de explicación 15 px `--muted` con `max-width: 65ch` (542 px medidos,
    65,11ch; hasta 67 caracteres visibles por línea en escritorio según el glifo) que
    dice qué hay y qué se puede hacer. `.biblioteca-falta p` comparte el mismo límite.
  - Una acción secundaria cuando existe salida: «Quitar filtros» en los vacíos por
    filtro, «Abrir el catálogo» en la colección vacía, «← Mi colección» en la obra no
    disponible.
- **Dónde y con qué copy:** «Mi colección» / «Sin coincidencias» con «Quitar filtros» o
  «Colección vacía» con «Abrir el catálogo» (`Home.razor`); «Catálogo» / «Sin resultados»
  con «Quitar filtros» si hay filtros activos (`Biblioteca.razor`); «Cuarentena» / «Sin
  filas pendientes» con la explicación de que lo no conciliable aparecerá ahí
  (`Cuarentena.razor`); «Obra» / «Ficha no disponible» con «← Mi colección»
  (`Obra.razor`). Un botón «Quitar filtros» nunca repite el nombre accesible «Limpiar
  filtros» del panel.
- **Medido:** las cinco variantes (incluida la portada sin colección) se capturaron y
  comprobaron a 320, 375, 768, 1024 y 1440 px (40 capturas de estados, 160
  comprobaciones y 30 de medida de líneas); el ancho de línea queda entre 24,86ch y
  65,11ch y nunca supera 65,11ch.

### 4.12 Confirmación destructiva y formularios modales

- **Web:** `<dialog>` nativo con `showModal()`; ancho `min(480px, calc(100vw - 32px))`,
  fondo `--paper-deep`, borde 1 px `--line-strong`, padding 24, radio 0; `::backdrop`
  con `--scrim`. Título 20 px, mensaje 15 px `--muted` o `--ink`, acciones al pie: a la
  derecha desde 480 con «Cancelar» (secundario, foco inicial) y la destructiva («Dar de
  baja», variante peligro); en 320–375, apiladas a ancho completo, destructiva abajo.
  Esc cierra sin ejecutar; al cerrar devuelve el foco al disparador. Un 409 de baja se
  muestra dentro del diálogo como aviso de error con el mensaje de la API, sin cerrar.
- **Android:** modal propio en capa superpuesta (`Grid` con scrim `Scrim` y `Border`
  `PaperDeep` con `LineStrong`), nunca `DisplayAlert`. Botones en columna a ancho
  completo: secundario «Cancelar» arriba y peligro abajo, 48 dp; foco inicial en
  «Cancelar»; botón atrás del sistema equivale a cancelar.
- **Formularios de alta/edición del Catálogo:** panel `--paper-deep` con borde
  `--line-strong` (capa destacada, no tarjeta dentro de tarjeta), mismo patrón de campos y
  acciones «Guardar cambios» / «Cancelar»; errores de validación por campo y resumen en
  aviso de error arriba del formulario con `role="alert"` y foco al primer campo inválido.

### 4.13 Paginación (`.paginado`)

- Botones de 44×44 mínimo, texto 13 px, borde 1 px `--line-strong`, fondo transparente;
  hover `--surface-hover` con borde `--accent`; página actual `aria-current="page"` con
  fondo `--surface-selected`, borde 1 px `--accent`, texto `--ink` (10,43:1); botón
  deshabilitado cuando no hay página anterior/siguiente con opacidad 0,55 y atributo
  nativo; «Anterior» y «Siguiente» con texto visible, no solo flecha. Separación 8 px;
  en 320 se envuelve a dos filas sin romper etiquetas.

### 4.14 Fila de ficha en detalle (`li.tomo`)

- Fondo `--surface`, borde 1 px `--line`, padding 12–16, separación 12 entre filas; a la
  izquierda número/código en `--ink` (15 px, peso 600) y edición/formato en `--muted`
  13 px; a la derecha los dos toggles. Hover `--surface-hover` con borde `--accent`.
  Si la ficha está en ambos estados, el lateral no lleva banda de color: el estado se lee
  en los toggles y en los recuentos de la cabecera. Si falla una actualización, el aviso de
  error de la fila aparece debajo de los toggles.
- Selector e2e conservado: `.lista li.tomo`.

### 4.15 Fuentes externas (retirado)

Las fuentes externas, sus ejecuciones, conflictos y procedencia se retiraron en la migración a Docker local del 27 de diciembre de 2026. El Catálogo es propio: no quedan secciones de fuentes, botones de sincronizar ni insignias de conflicto en web ni en Android.

### 4.16 Enlaces y foco global web

- Enlace en texto: `--accent-hover` en hover, subrayado visible; en foco, contorno 2 px
  `--accent` offset 4. Enlace de salto «Saltar al contenido» se conserva como primera
  parada de teclado.
- `:focus-visible` nunca se elimina; los títulos enfocados por navegación (`h1`, `h2` con
  `tabindex="-1"`) no muestran contorno. `lang`, `<title>` y meta descripción se mantienen
  en `index.html` (verificar en render).

---

## 5. Pantallas web

Común a todas: `MainLayout` con cabecera (§4.1), `<main class="contenido" id="contenido">`,
pie de identidad; contenedor máximo 1260 px centrado, padding lateral 16/20/24/32/40 según
§7; foco inicial en `h1` tras navegación de ruta. Los estados de carga usan `.estado-carga`;
error con «Reintentar» en `.aviso.error` con `role="alert"`; éxito con `role="status"`.

### 5.1 «Mi colección» (`/`)

- **Propósito:** portada de la cuenta con grupos por obra y editorial, recuentos y acceso
  a la búsqueda por código y escáner.
- **Jerarquía:** antetítulo «Mi colección» (11 px caja alta `--accent` si es el único
  acento del bloque), `h1` «Mi colección» (`--text-page`), resumen de recuentos totales
  como texto plano «Tengo: N · Leído: M» en `--accent` y `--state-ok` sobre `--paper`;
  después barra `.barra-coleccion` con el buscador por código compacto (§4.5) visible de
  entrada, sin caja, a la izquierda, y las acciones «Filtros»
  (`button[aria-controls="panel-filtros"]`) y «Catálogo» alineadas a la derecha; después
  panel `#panel-filtros` plano sin caja (borde inferior en móvil, borde derecho de 1 px en
  escritorio); rejilla `.ficha` y paginación `.paginado`.
- **Escritorio:** desde 1024, `#panel-filtros` ocupa 224 px (`14rem`) a la izquierda con
  borde derecho `--line` y la rejilla va
  a la derecha con `gap: 24`; a 1024 la rejilla es de 2 columnas; a 1440 (contenedor 1260)
  de 3 columnas. El panel se pliega con el botón, que lleva `aria-expanded` y texto
  «Filtros». En carga de escritorio (≥1024) empieza abierto (`comictecaEsEscritorio` en
  `js/disposicion.js`, con reserva `false`); en móvil y tableta empieza plegado. Cerrado
  queda fuera de foco e interacción con `aria-hidden="true"` e `inert`. En <1024 el panel
  ocupa el ancho y se pliega encima de la rejilla con borde inferior; `overflow: visible`
  para no recortar el foco.
- **Rejilla:** `.ficha` con título 20 px, editorial 13 px caja baja, recuentos planos
  (`Tengo N`, `Leído N`, `Sin marcas`, `N en catálogo`); enlace a
  `/obra/{ObraId}?editorial=`. Datos desde la API, sin filtrar en cliente.
- **Estados:** carga con `.estado-carga` (cargador + «Cargando tu colección…»); vacío
  por filtros: `.vacio` con etiqueta «Mi colección», título «Sin coincidencias»,
  explicación con el filtro y «Quitar filtros» (el botón del panel mantiene «Limpiar
  filtros», sin duplicar nombre accesible); vacío sin colección: etiqueta «Mi
  colección», título «Colección vacía», explicación y «Abrir el catálogo»; error:
  `.aviso.error` con «Reintentar» y sin borrar los filtros actuales; error de búsqueda
  por código: `.busqueda-codigo + .aviso.error`; actualización de página:
  `.estado-carga` con «Actualizando la colección…» dentro de `.coleccion-lista`,
  `aria-busy="true"` en `.coleccion-contenido` y `.paginado`, y «Anterior»/«Siguiente»
  deshabilitados; éxito tras guardar toggle: `role="status"` breve.
- **Cambio de filtro:** reinicia página y recarga; el foco se mantiene en el control que
  cambió.
- **Selectores e2e conservados:** `.ficha`, `.ficha .titulo`, `.coleccion-contenido`,
  `.paginado`, `.estado-carga`, `#panel-filtros`,
  `button[aria-controls="panel-filtros"]`, `form.busqueda-codigo`,
  `.busqueda-codigo + .aviso.error`, `details.cuenta`, `.cuenta summary`.

### 5.2 Detalle de obra (`/obra/{ObraId}?editorial=`)

- **Propósito:** todas las fichas de una obra y editorial con sus estados de cuenta.
- **Jerarquía:** enlace «Volver a Mi colección» (44 de alto); cabecera
  `.detalle-cabecera` con `h1` 28–36 px, `.editorial` en 13 px caja baja `--muted`, fila
  `.recuentos-obra` con recuentos planos «Tengo N» (`--accent`), «Leído N»
  (`--state-ok`) y
  «Total N» (`--muted`), sin píldora ni borde; aviso de error de actualización si existe; lista `.lista` de
  `li.tomo` con toggles independientes; estado vacío `.vacio` («Obra» / «Ficha no
  disponible» / explicación / «← Mi colección») si la API no devuelve fichas; carga con
  `.estado-carga` (cargador + «Cargando la obra…»).
- **Interacción:** marcar/desmarcar envía `PUT` y actualiza recuentos del grupo; quitar
  ambas marcas elimina la asociación sin diálogo; un fallo revierte y muestra el aviso con
  «Reintentar» en la fila y un aviso general si persiste.
- **Selectores e2e conservados:** `.detalle-cabecera .editorial`, `.lista li.tomo`.

### 5.3 Catálogo (`/biblioteca`)

- **Propósito:** administración separada del Catálogo: consulta paginada, ficha, alta,
  edición, baja con confirmación e importación CSV. No ofrece «Lo
  tengo» ni alta en la colección.
- **Jerarquía:** `h1` «Catálogo»; buscador por código (§4.5) con el mismo patrón compacto
  que la portada, sin caja exterior y con placeholder «Buscar por EAN/ISBN», en
  `form.busqueda-codigo` con el campo `#biblioteca-codigo`, botón primario
  «Buscar en el catálogo» (`Mensajes.Buscar`) y botón secundario «Escanear código»,
  apilado con el campo en la fila completa y dos columnas de botones debajo en móvil, y
  fila `1fr auto auto` desde 768; formulario de filtros separado
  `form.biblioteca-filtros` con título, colección, editorial y número (sin campo de
  código) en rejilla de 1 columna en móvil, 2 desde 768 y 4 desde 1024, botones «Aplicar
  filtros» (`Mensajes.AplicarFiltros`) y «Limpiar filtros»; lista paginada de fichas en
  `.ficha` o filas con acciones «Ver ficha» / «Editar ficha» (secundarios) y «Dar de
  baja» (peligro); paginación;
  sección «Importar CSV» con `textarea` y selector de archivo (web) y botón «Importar
  CSV», explicación de formato y límite de 1 MB; errores por fila/campo/motivo en aviso
  de error con lista, sin cambios si el lote es inválido.
- **Búsqueda y filtros independientes:** `form.busqueda-codigo` solo normaliza y valida
  el código y no comprueba el número ni las longitudes de los filtros; un número
  inválido en `form.biblioteca-filtros` no bloquea la búsqueda por código. «Aplicar
  filtros» valida solo los campos de filtros y no reenvía el código escrito: lo limpia
  si la validación pasa, de modo que cada formulario gobierna su propio criterio.
- **Carga:** el Catálogo pide la lista paginada y muestra su cargador, error con
  «Reintentar» y éxito.
- **Ficha y edición:** panel destacado `--paper-deep` con borde `--line-strong` para alta
  y edición, campos con validación y motivo; guardar/cancelar; baja con diálogo de
  confirmación; 409 por tomo heredado se muestra como aviso de error con el texto de la
  API; si una búsqueda por código no encuentra ficha, se explica que no está en el
  Catálogo y se ofrece ir a administración (alta) sin crear nada automáticamente.
- **Estados:** carga con `.estado-carga` (cargador + «Cargando el catálogo…»); vacío
  `.vacio` con etiqueta «Catálogo», título «Sin resultados», explicación «No hay fichas
  que coincidan con la búsqueda.» y «Quitar filtros» si hay filtros activos (el panel
  conserva «Limpiar filtros»); si el código no está en el Catálogo se muestra
  `.biblioteca-falta` con «El código … no está en el catálogo. Incorpóralo como ficha
  desde administración.» y «Crear ficha con este código»; error con «Reintentar», éxito
  de alta/edición/importación con aviso de éxito `role="status"`.
- **Textos:** los de `Comicteca.Client/Biblioteca.cs` se conservan salvo cambio aprobado
  en el mismo lote; no se inventan nuevos mensajes de API.

### 5.4 Cuarentena (`/cuarentena`)

- **Propósito:** filas heredadas «sin conciliar» en solo lectura; separada de la
  colección y del Catálogo.
- **Estructura:** `h1` «Cuarentena», explicación de que no cuenta como colección ni
  catálogo, lista de filas con serie/editorial/número/edición/código y la marca «sin
  conciliar» como insignia `--state-neutral-bg` con texto `--state-neutral`; sin acciones
  de editar, borrar, crear ni enlazar; estados de carga, error con «Reintentar», sesión y
  lista vacía equivalentes; en móvil cada fila apilada; en escritorio, tabla con
  `overflow-wrap: anywhere`.

### 5.5 Diagnóstico (`/diagnostico`) y Privacidad (`/privacidad`)

- **Propósito:** páginas informativas de la sesión y del tratamiento de datos.
- **Estructura:** prosa con `h1`, `h2` de 24 px, párrafos de 15 px con `max-width: 68ch`
  en `.texto-largo` (medido 68,11ch y hasta 73 caracteres visibles por línea, dentro de
  la regla de 45–75); definiciones o listas con separación de 12; enlaces con foco; sin
  tarjetas anidadas ni colores de estado salvo que comuniquen un estado real.
  Diagnóstico muestra el estado de sesión y de la API con insignias ok/warn/info/neutral
  según el resultado.
- **Estados:** carga, error con «Reintentar» si consulta a la API, sin estado vacío
  aplicable.

### 5.6 Acceso local (`Acceso`) y 404 (`NotFound`)

- **Entrada:** bloque centrado `.entrada` con antetítulo 11 px, `h1` display 40–56 px,
  explicación breve 15 px `--muted`, botón primario de 48 px y ancho mínimo 12rem; error
  de sesión o caducidad en `.aviso.error` debajo; opcionalmente un halo radial de acento
  (máximo uno por vista) detrás del titular, nunca en pantallas de datos. Sin dependencia
  de JS para verse (`opacity` solo bajo clase `.js`).
- **Acceso (`Acceso.razor`):** mismo bloque `.entrada`, campo «Clave de acceso» y botón
  primario «Entrar»; con clave vacía muestra «Escribe la clave de acceso.», con clave
  incorrecta «La clave no es correcta.» y con clave correcta vuelve a `/`. El cierre de
  sesión limpia `comicteca.clave` y navega a la portada.
- **404 (`NotFound.razor`):** `.entrada` con antetítulo «Error 404», «Esta página no
  existe», explicación y botón primario «Volver a Mi colección». Medido a 320/375/768/
  1024/1440 sin desbordamiento en la e2e.
- **404:** `h1` display, explicación de que la ruta no existe, botón primario «Volver a Mi
  colección»; mismo fondo y foco.

---

## 6. Pantallas Android (MAUI)

Común: `ContentPage` con fondo `Paper`; `CabeceraApp` arriba (§4.1); contenido en
`ScrollView` con padding horizontal 16 dp y vertical 16 dp; tarjetas `Surface` con
`Stroke` `Line`, padding 16, radio 0; sin tarjetas dentro de tarjetas; botones 48 dp de
alto; toggles 48 dp; texto base 15 sp; mínimo informativo 12 sp; foco/anillo 2 px
`Accent`; pulsado `SurfaceHover` o `SurfaceSelected`; carga inicial con bloques
estáticos `Esqueleto` (`BoxView` `SurfaceHover`, sin animación) y `ActivityIndicator`
en acciones en curso (§4.10), error con aviso `SurfaceDeep` + borde `Warning` y botón
«Reintentar».
Los `AutomationId` y textos que use la e2e Android se conservan o se actualizan en el
mismo lote; la e2e se actualizó al menú superpuesto y a los filtros plegables y se
ejecuta en emulador contra el APK compilado. Como Android aplica `FLAG_SECURE`, no hay
capturas reales de pantalla: la verificación visual en dispositivo queda **Parcial**.

### 6.1 `InicioPage` («Mi colección»)

- **Estructura:** título 28 sp, resumen de recuentos con texto plano «Tengo: N · Leído: N»
  en `Accent` y `Ok`; buscador por código compacto sin `Tarjeta` exterior, con etiqueta
  `Buscar por EAN/ISBN` en estilo `Meta`, `Entry` con placeholder «EAN-13 o ISBN» y
  botones «Buscar» y «Escanear
  código» (48 dp; el campo ocupa la fila completa y los botones comparten dos columnas); botón
  «Filtros» que abre el panel plegable con editorial y texto (sin navegación dentro);
  tarjetas de grupo con título 18–20 sp, editorial 13 sp `Muted`, fila horizontal de
  recuentos planos `Tengo N` (`Accent` negrita), `Leído N` (`Ok` negrita), `Sin marcas` y
  `N en catálogo` (`Muted`),
  pulsado `SurfaceHover`; paginación con botones 44–48 dp y página actual
  `SurfaceSelected` con borde `Accent`; estados de carga, vacío, error con «Reintentar».
- **Escaneo:** al pulsar «Escanear código» se pide permiso en ese momento, se abre `EscanerPage`
  y la cámara se detiene al leer, cancelar o cerrar; si se deniega o no hay cámara, se
  explica en aviso y se puede teclear el código. Escanear solo busca y confirma.

### 6.2 `ObraPage` (detalle)

- **Estructura:** cabecera con volver, título de obra 24 sp, editorial 12 sp `Muted`,
  recuentos planos «Tengo N» (`Accent`), «Leído N» (`Ok`) y «Total N» (`Muted`) que se
  actualizan al cambiar un estado; lista de fichas con `FilaTomo` (fondo `Surface`, borde `Line`) y dos toggles
  independientes de 48 dp con los colores de §4.6 («Tengo» `Accent`, «Leído» `Ok`, ambos
  con texto `Paper` y ✓; apagados borde `LineStrong` y texto `Ink`); estado de guardado y
  error con «Reintentar» en la fila; carga y vacío.

### 6.3 `BibliotecaPage` (Catálogo)

- **Estructura:** búsqueda paginada con campos y botones 48 dp; buscador por código
  compacto fuera del panel de filtros, con etiqueta `Buscar por EAN/ISBN` en estilo `Meta`,
  `Entry` con placeholder «Buscar por EAN/ISBN», botón «Buscar» y botón secundario
  «Escanear código»; barra de acciones con «Nueva ficha» e «Importar CSV» ambos
  secundarios y el resumen paginado; panel «Filtrar fichas» con título, colección,
  editorial y número; lista de fichas con acciones «Ver ficha», «Editar ficha», «Dar de baja»; alta y edición en formulario
  apilado; baja con modal propio de confirmación; importación CSV pegando texto en un
  `Editor` (sin selector de archivo del sistema) con botón «Importar CSV» y errores por
  fila/campo/motivo; sin «Lo tengo» ni alta en colección; estados de carga, vacío, error y
  éxito equivalentes a web. No quedan secciones de fuentes externas.

### 6.4 `CuarentenaPage`

- Lista de solo lectura con filas de cuarentena y la insignia «sin conciliar»
  (`NeutralTint` + `Neutral`); explicación de que no cuenta como colección ni catálogo;
  sin acciones; estados de carga, error con «Reintentar», sesión y vacío.

### 6.5 `PrivacidadPage` (nueva) y Diagnóstico

- `PrivacidadPage` implementada con el mismo texto de la web y estructura de prosa
  (título 28 sp, secciones 22 sp, cuerpo 15 sp, enlaces `Accent`), accesible desde el
  menú de la cuenta. Diagnóstico con estado de sesión y API y las mismas insignias
  semánticas que web. Ambas con carga/error equivalentes. Sin captura real por
  `FLAG_SECURE`: queda **Parcial** hasta revisión en dispositivo.

---

## 7. Adaptación por ancho y reglas de e2e

### 7.1 Tabla de anchos (web)

| Medida | Margen lateral | Cabecera | Buscador por código | Filtros + rejilla | Tarjetas | Ventana/diálogo |
|---|---|---|---|---|---|---|
| 320 px | 16 px | 64 px alto; nombre de cuenta truncado sin desaparecer; menú máx. `calc(100vw - 32px)` | Campo a ancho completo y botones «Buscar» y «Escanear código» en dos columnas; texto del botón en una línea | Panel plegado a ancho completo con borde inferior; rejilla 1 columna; filtros del Catálogo 1 columna | Padding 16; toggles 2 columnas a ancho completo; título 20 px | `min(480px, calc(100vw - 32px))`; acciones apiladas; sin desbordamiento horizontal (medir con `overflow-x: clip` desactivado para detectar) |
| 375 px | 20 px | 64 px | Igual que 320 con más aire | Panel plegado; 1 columna | Padding 16 | Igual |
| 768 px | 24 px | 78 px | `1fr auto auto` | Panel plegado o desplegable ancho completo; rejilla 2 columnas | Padding 20 | 480 px; acciones a la derecha |
| 1024 px | 32 px | 78 px | Fila | Panel 224 px (`14rem`) a la izquierda con borde derecho + rejilla 2 columnas; gap 24 | Padding 20 | 480 px |
| 1440 px | 40 px (contenedor 1260 centrado) | 78 px | Fila | Panel 224 px + rejilla 3 columnas; gap 16–24 | Padding 20 | 480 px |

- Hasta 767 px el buscador muestra el campo a ancho completo y los dos botones en dos
  columnas iguales; desde 768 la rejilla es `1fr auto auto`. Por debajo de 520 px la cabecera reduce el gap y limita el nombre
  de cuenta a `min(42vw, 11rem)` sin ocultarlo. El pie cambia a `auto 1fr` por debajo de
  640 px.
- Los filtros del Catálogo están en un formulario separado del buscador por código y
  pasan de 1 columna a 2 desde 768 y 4 desde 1024 (medido). Los vacíos usan padding 32
  en móvil y 48 desde 768.
- Revisar además a zoom 200 % (equivale a ~640 CSS px en 1440) y con
  `prefers-reduced-motion: reduce`: sin animación del cargador y sin transiciones de
  color.
- La rejilla no se deja empujar: pistas `minmax(0, 1fr)`, titulares con
  `overflow-wrap: anywhere` o `break-word` y `min-width: 0`.
- Altura de fila táctil ≥44 en todos los anchos; el foco nunca queda bajo la cabecera
  sticky al saltar por ancla (`scroll-padding-top`).

### 7.2 Android

- Teléfonos de 320–375 dp de ancho (y 411 dp habitual): una columna, padding 16 dp,
  botones y toggles a ancho completo o dos columnas de 48 dp; sin texto por debajo de
  12 sp salvo etiquetas en caja alta (mínimo 12 sp en Android).
- Tabletas 768–1024 dp: contenido centrado con ancho máximo 840 dp y rejilla de 2–3
  columnas de tarjetas; la cabecera mantiene el menú de cuenta superpuesto.
- Emulador de teléfono API 35 disponible para la e2e; tableta y dispositivo físico no
  disponibles en este entorno: se declaran `no medido` y el estado queda **Parcial**; no
  se aprueba por lectura del XAML. `FLAG_SECURE` impide capturas de pantalla en Android;
  la medición posible es por uiautomator y la jerarquía de accesibilidad.

### 7.3 Selectores y textos que la e2e web espera (no romper sin actualizar la prueba)

Conservar tal cual o actualizar `tests/e2e/prueba-web.js` en el mismo lote:

- `.ficha`, `.ficha .titulo`, `.coleccion-contenido`, `.paginado`, `.estado-carga`,
  `.lista li.tomo`, `.detalle-cabecera .editorial` (texto exacto `Tengo: N · Leído: M`),
  `.ficha` con `Tengo N` y `N en catálogo` como texto plano (ya no `de N en el catálogo`
  ni píldora `.tomos`), `.aviso` para error y éxito, botones
  «Anterior» y «Siguiente» en `.paginado` y toggles con `aria-label` exacto «Tengo: …» y
  «Leído: …».
- `#panel-filtros`, `button[aria-controls="panel-filtros"]`, `details.cuenta`,
  `.cuenta summary`, `form.busqueda-codigo`, `.busqueda-codigo + .aviso.error`,
  `#biblioteca-codigo`.
- En el Catálogo, `form.busqueda-codigo` conserva un único botón de envío con el texto
  «Buscar en el catálogo»; el formulario `form.biblioteca-filtros` usa «Aplicar filtros»
  y «Limpiar filtros». Los vacíos ofrecen «Quitar filtros» (nunca duplican «Limpiar
  filtros»). Cuarentena conserva «No hay filas en cuarentena.».
- Cualquier texto de botón, aviso o estado que la prueba compruebe: antes de sustituir una
  página se anota qué enlaces, campos, botones y anclas tenía y se verifica que siguen
  todos; un rediseño que rompe una ruta, la descarga o un filtro no es un rediseño.

---

## 8. Verificación y criterios de aceptación

Orden de comprobación sobre render real; lo aporta quien programa o el agente padre y lo
revisa `revisor-visual` antes de publicar. Lo que no se pueda medir será `no medido` y no
cuenta como aprobado.

1. **Superficies y tamaños:** capturas o mediciones a 320, 375, 768, 1024 y 1440 px de
   ancho, zoom al 200 %, con movimiento reducido activado; en Android, 320–375 dp de
   teléfono y 768–1024 dp de tableta si están disponibles.
2. **Medidas en este orden:** contraste; suelo de 11 px (Android 12 sp informativo);
   objetivo táctil de 44; medida de línea de 45–75 caracteres; orden y nivel de titulares
   sin saltos; desbordamiento a 320; foco visible y sin transición; etiqueta de botón sin
   partirse; texto tapado por otro elemento, incluido el titular que queda bajo la
   cabecera al saltar por ancla (solo se exceptúan avisos flotantes); `lang`, `<title>` y
   descripción.
3. **Inventario:** si se sustituye una página, anotar antes qué enlaces, campos, botones y
   anclas tenía y comprobar después que siguen todos.
4. **Familia y reglas:** un solo acento; ningún hex fuera de la tabla cerrada; radio solo
   en etiqueta (`4px`), píldora (`999px`) y círculo (`50%`); un halo por vista; uso de
   estado conforme a §2.5; `--line-strong` nunca sobre hover/seleccionado.
5. **Medido frente a gusto:** separar lo medido de lo opinable; si es gusto, se dice y no
   cuenta como hallazgo.
6. **Comparación:** las pantallas nuevas se comparan con las tres existentes; una que se
   separa sin motivo o repite la anterior es un hallazgo.

**Evidencia recogida el 27 de diciembre de 2026 (web):**

- 30 capturas y medidas a 320, 375, 768, 1024 y 1440 px en 6 pantallas base (Mi
  colección, detalle de obra, Privacidad, Cuarentena, Catálogo, Diagnóstico), sin
  desbordamiento horizontal (`scrollWidth` ≤ `clientWidth`) y sin fuentes informativas
  menores de 11 px en ninguna. Medidas base: cuerpo 15 px, `h1` 28 px por debajo de 768
  y 36 px desde 768; cabecera de 64 px en móvil y 78 desde 768; márgenes laterales de
  16/20/24/32/40 px; contenedor de 1260 px; pie de 107 px a 320 y 82 desde 768 sin
  desbordar; listas de Mi colección de 1/1/2/2/3 columnas y del Catálogo de 1/1/1/2/3;
  filtros del Catálogo de 1/1/2/4/4 columnas; menú cerrado en todas; foco por teclado
  `solid 2px rgb(56, 189, 248) offset 4px`, sin `box-shadow`. Único objetivo menor de
  44 px: el enlace inline «aviso privado de vulnerabilidades» en Privacidad (17 px de
  alto, excepción WCAG 2.5.8 de enlace en prosa; no se toca).
- Repetición fresca el 27 de diciembre tras el ajuste de recuentos planos y buscador
  compacto (15 capturas: Mi colección y Catálogo a los cinco anchos y panel pulsado):
  `scrollWidth` ≤ `clientWidth` en todos; 0 objetivos menores de 44 px y 0 fuentes
  menores de 11 px en Mi colección; resumen de cabecera y recuentos de tarjeta en 13 px
  planos (sin píldora ni borde), título de tarjeta 20 px, editorial 13 px caja baja;
  botones web de 44 px de alto y 13 px de texto («Buscar», «Escanear código», «Filtros»,
  «Catálogo»; «Escanear código» en una línea); campo del Catálogo 16 px y 44 px de alto;
  gap de la rejilla de filtros 24 px; padding de tarjetas, panel de filtros del Catálogo
  y ficha de 16 px en móvil y 20 px desde 768 (§2.7b); «Nueva ficha» y el botón de
  Catálogo medidos a 44 px y 13 px de texto; a 320/375 el botón del Catálogo muestra
  «Buscar» y su etiqueta accesible es «Buscar en el catálogo».
- 40 capturas y 160 comprobaciones de 8 estados a los cinco anchos: 404, entrada de
  sesión, vacío de Mi colección por filtro (etiqueta, título, explicación y «Quitar
  filtros»), Mi colección sin colección («Mi colección» / «Colección vacía» / «Abrir el
  catálogo»), vacío de Obra, vacío del Catálogo por filtro (etiqueta, título, explicación
  y «Quitar filtros»), código ausente (`.biblioteca-falta`, aviso y «Crear ficha con este
  código») y vacío de Cuarentena. Comprueban etiquetas, títulos, textos, `max-width:
  65ch`, botón único «Buscar en el catálogo» en `form.busqueda-codigo`, «Escanear
  código» y «Aplicar filtros». Sin desbordamiento ni fuentes menores de 11 px.
- 20 capturas y 65 comprobaciones de 4 estados de interacción ×5 anchos: carga con
  `/api/mi-coleccion` retenida (`.cargador` visible + «Cargando tu colección…»), error
  500 con «Reintentar» que recupera la lista, éxito al guardar un estado en Obra
  (`.aviso.exito` «Estados guardados.» y restauración) y deshabilitado durante la
  actualización con «Siguiente» («Actualizando la colección…» con cargadores y
  «Anterior»/«Siguiente» deshabilitados). Sin desbordamiento, mínimo 11 px y menú
  cerrado en todos.
- Medida de líneas: 30 comprobaciones sobre 55 párrafos. `.vacio p` y
  `.biblioteca-falta p` tienen `max-width: 65ch` (542 px, 65,11ch) y ancho real entre
  24,86ch y 65,11ch según el ancho, con hasta 67 caracteres visibles por línea en
  escritorio y 23–34 en móvil; `.texto-largo` de Privacidad tiene `max-width: 68ch` (567
  px, 68,11ch), hasta 73 caracteres visibles por línea en escritorio y 32,78ch (hasta
  36) a 320 px. En escritorio todo queda entre 45 y 75 caracteres; en móvil no desborda.
- Panel de filtros en carga fresca (10 capturas, 5 anchos × estado inicial y pulsado):
  plegado de entrada a 320, 375 y 768 (`aria-expanded="false"`, 1 px de alto con borde
  inferior, `aria-hidden="true"`) y abierto a 1024 y 1440 (224 px de ancho × 182,56 px,
  borde derecho 1 px `--line`, sin caja exterior); al pulsar el botón invierte su estado
  (abierto a ancho completo en móvil y tableta: 273, 320 y 705 px; 0×0 plegado en
  escritorio); a 1024 la lista pasa de 2 a 3 columnas y a 1440 sigue en 3; sin
  desbordamiento.
- Zoom al 200 %: 4 capturas y medidas (Mi colección y Catálogo a 640×450 y 720×450) con
  reflujo, 0 desbordamientos, mínimo 11 px y 0 objetivos menores de 44 px.
- `prefers-reduced-motion: reduce`: `transition: none 0s` en botones y
  `animation: none 0s` en `.cargador` (anillo estático).
- Teclado: 35 pasos de Tab desde el inicio de Mi colección a 375 px, 35/35 con foco
  visible, empezando por «Saltar al contenido», la marca, la cuenta, el campo de código,
  «Buscar», «Escanear código», «Catálogo», «Filtros», las 24 fichas de la página,
  «Siguiente» y «Volver arriba». Menú de cuenta: Enter abre, Escape cierra y devuelve el
  foco; Tab entra en «Catálogo» con foco visible; Enter navega y el menú queda cerrado.
  Diálogo modal del Catálogo: abre con el foco en `input#ficha-coleccion`, 9 elementos
  enfocables, Tab desde el último vuelve al primero, Escape cierra y devuelve el foco a
  «Nueva ficha».
- Contraste medido sobre píxel renderizado (captura normal frente a captura con texto
  transparente y espera de 300 ms para la transición de color): **56 pares, 0 fallos**;
  texto ≥ 4,5:1 y controles, bordes y foco ≥ 3:1. Valores representativos: campo de
  código 18,31 de texto y 3,70 de borde; botón primario 8,75 de texto y 7,35 de borde;
  foco en campo 7,35 con anillo detectado (delta 0,0); foco en ficha 8,75 con anillo
  detectado; aviso de error 18,31; vacío del Catálogo con etiqueta 7,69, título 15,05,
  texto 7,69 y borde del botón 3,70; enlace de Privacidad 8,75.
- 171 comprobaciones de `tests/e2e/prueba-web.js` en verde y 1 observada (la API no
  revoca una clave copiada tras cerrar sesión), y 27 de privacidad, repetidas en pila
  fresca el 28 de diciembre de 2026 con la clave local y el CSV montado.
- Huellas de `wwwroot/identidad/SHA256SUMS` verificadas contra el paquete `2.3.0`.
- Excepciones tipográficas conscientes: los botones de acción y el texto de los toggles
  miden 13 px en caja baja (no 11 px), y el resumen y los recuentos de Mi colección son
  texto plano de 13 px sin píldoras; las etiquetas de sección y los datos auxiliares
  mantienen el mínimo de 11 px.
- Veredicto de la ronda final de `revisor-visual`: **Apta con observaciones** el 27 de
  diciembre de 2026, sin hallazgos bloqueantes, altos ni medios; las dos bajas —padding
  16/20 frente al `clamp` anterior y los selectores del script de medidas— quedaron
  corregidas y remedidas en la última pasada.

**Evidencia Android:** 217 pruebas del núcleo (`tests/Comicteca.App.Tests`) en verde y
APK Release compilado sin avisos. Los últimos ajustes de paridad separan dos niveles: los
recuentos planos de `ObraViewModel` están cubiertos por las pruebas del núcleo, mientras
que la separación del buscador compacto y el panel en `BibliotecaPage`, el `FlexLayout`
con salto de línea y el texto corto «Buscar» con descripción accesible solo están
compilados; la lectura de XAML no aprueba layout y falta medirlos en emulador. La e2e
Android se adaptó al menú superpuesto, los filtros plegables, la privacidad, los estados
de cuenta y la clave local en HTTP, y queda pendiente de repetir en emulador API 35; la
última pasada en verde fue de 84 comprobaciones sobre el APK anterior a los últimos
ajustes de paridad. Sin capturas por `FLAG_SECURE`, sin tableta ni dispositivo físico:
**Parcial**.

**Evidencia mínima por entrega:**

- Capturas por pantalla y ancho en web y Android, más zoom 200 % y movimiento reducido.
- Tabla de medidas: tamaños de fuente computados, alturas de objetivos táctiles,
  `scrollWidth` frente a `clientWidth` a 320, contraste de las parejas de color reales
  (texto y fondo computados, borde sobre fondo), y posición/visibilidad del foco.
- Recorrido de teclado documentado: orden de Tab, Enter en formularios, Esc en menú y
  diálogo, devolución del foco al cerrar.
- Matriz de estados por pantalla: carga, vacío, error con reintento, éxito y
  deshabilitado.
- Resultado de `tests/e2e/prueba-web.js` y de la e2e Android si cambia algún selector o
  texto; si no se ha ejecutado en dispositivo, `no medido`.
- Comprobación de huellas de `wwwroot/identidad/SHA256SUMS` sin cambios o bump
  coordinado con la versión local en uso.

**Criterios de aceptación globales:**

- Los tokens de §2.4 son los únicos valores de color de la interfaz; base de marca sin
  cambios; ratios mínimos cumplidos en render (4,5:1 texto, 3:1 controles, bordes e
  indicadores).
- Web y Android cubren el mismo patrón en el mismo lote; si uno queda pendiente, el
  estado es **Parcial** y se dice.
- No hay regresiones de rutas, enlaces, filtros, búsqueda por código, importación ni
  sesión; la e2e web pasa y la de Android se actualiza o se documenta qué falta.
- Ningún capítulo se marca **Validado** sin captura o medición real; la web tiene
  medición, capturas y veredicto **Apta** de `revisor-visual`, y Android sigue
  **Parcial** por falta de captura real y medición en dispositivo.

---

## 9. Orden de implementación y archivos

| Prioridad | Paso | Archivos o ámbito | Condición |
|---|---|---|---|
| 0 | Aprobación del propietario de §2 (revisión de paleta) y publicación de la capa de identidad con la versión nueva y sus huellas | Capa pública de identidad (fuera de este repo) y `AGENTS.md` | Hecho: paquete `2.3.0` verificado y copiado con `SHA256SUMS`; etiqueta `identidad-v2.3.0` publicada el 28 de diciembre de 2026 |
| 1 | Tokens y paleta en ambos clientes | `src/Comicteca.Web/wwwroot/css/app.css` (`:root` y base), `src/Comicteca.App/Resources/Styles/Colors.xaml` (retirar `WarningBright`, añadir claves), `src/Comicteca.App/Resources/Styles/Styles.xaml` (tipografía, campos, botones, toggles, tarjetas, filas) | Base de marca intacta; paridad de claves web/Android |
| 2 | Componentes comunes web | `app.css`: botón primario/secundario/discreto/peligro/icono, campo, aviso, insignia, tarjeta, toggle, carga (`.estado-carga` y `.cargador`), vacío, diálogo, paginación, foco; `MainLayout.razor` solo si cambia el menú o el foco | Conservar selectores de §7.3 |
| 3 | Pantallas web | `Pages/Home.razor`, `Pages/Obra.razor`, `Pages/Biblioteca.razor`, `Pages/Cuarentena.razor`, `Pages/Diagnostico.razor`, `Pages/Privacidad.razor`, `Pages/Acceso.razor`, `Pages/NotFound.razor`, `Layout/MainLayout.razor` | Estados de carga/vacío/error/éxito en todas |
| 4 | Pantallas Android | `Pages/InicioPage.xaml`, `Pages/ObraPage.xaml`, `Pages/BibliotecaPage.xaml`, `Pages/CuarentenaPage.xaml`, `Pages/PrivacidadPage.xaml` (nueva), página de diagnóstico, `Views/CabeceraApp.xaml` y `.xaml.cs`, ViewModels en `src/Comicteca.App.Core` solo para el menú y la nueva página | Misma especificación que web; sin tarjetas anidadas; mínimo 12 sp |
| 5 | Textos compartidos | `src/Comicteca.Client/MiColeccion.cs`, `Biblioteca.cs`, `Cuarentena.cs` | Solo si cambia copy; conservar textos que comprueban las pruebas |
| 6 | Pruebas de interfaz | `tests/e2e/prueba-web.js` y la e2e Android | Actualizar en el mismo lote si cambia algún selector o texto; si no, no tocar |
| 7 | Documentación | `AGENTS.md` §Identidad visual y §Interfaz (tras aprobación), este `DESIGN.md` | Sin citar documentos ni repos privados |
| 8 | Medición y revisión | Capturas y medidas de §8 | La aporta quien programa; `revisor-visual` revisa antes de publicar |

---

## 10. Decidido, calculado, supuesto y no medido

**Decidido en esta especificación:**

- Mantener la paleta base y el tema oscuro; un solo acento de marca sin segundo acento
  decorativo.
- Ampliar la paleta operativa con `--surface-hover`, `--surface-selected`, tintes de
  estado al 18 %, `--scrim`, y renombrar la familia semántica con alias de compatibilidad.
- Permitir el estado como texto, punto, borde de su aviso, insignia teñida y relleno
  sólido de control de estado con texto `--paper`; prohibirlo como fondo de página,
  sección, tarjeta, adorno o borde lateral.
- `--line-strong` solo sobre superficie estática; `--accent` sobre hover/seleccionado.
- Separar lo global de identidad (reutilizable en web personal y biblioteca técnica) de lo
  específico de Comicteca (catálogo, colección, cuarentena, toggles).
- Tamaños y estados de componentes de §4, pantallas de §5 y §6, adaptación de §7 y
  evidencia de §8.

**Calculado:** los ratios de contraste de §2.4 y §2.10 con la fórmula WCAG 2.x sobre el
hex resuelto, comprobados en render sobre píxel real con 56 pares y 0 fallos según §8;
los valores resueltos de los `color-mix` (redondeo sRGB a 8 bits); las equivalencias de
tamaño entre CSS y XAML.

**Supuesto:** la percepción de «sosa» se corrige con la combinación de escalera de
superficies, color semántico en toggles/insignias/avisos y jerarquía tipográfica; no hay
todavía prueba con usuarios ni comparación medida antes/después. Los anchos de tableta
Android dependen de emulador o dispositivo disponibles.

**Medido en web el 27 de diciembre de 2026:** capturas y medidas a 320, 375, 768, 1024 y
1440 px de 6 pantallas base, 8 estados vacíos o de sesión, 4 estados de interacción
(carga, error con reintento, éxito y deshabilitado) y 10 capturas del panel de filtros en
carga fresca; medida de líneas de 30 comprobaciones sobre 55 párrafos (65ch/68ch); zoom
al 200 %; `prefers-reduced-motion`; recorrido de teclado de 35 pasos con 35/35 de foco
visible; menú y diálogo modal con teclado y trampa de foco; contraste sobre píxel
renderizado (56 pares, 0 fallos); tamaños computados, desbordamiento a 320 y 171
comprobaciones e2e web en verde y 1 observada, más 27 de privacidad; 369 pruebas .NET en
verde (300 de API/dominio y 69 del contrato compartido). Android: 217 pruebas del núcleo
en verde y e2e adaptada a la clave local pendiente de repetir en emulador API 35; la
última pasada en verde fue de 84 comprobaciones sobre el APK anterior a los últimos
ajustes de paridad. El estado de la web es **Validado en local** con
veredicto **Apta con observaciones** de `revisor-visual` en la ronda final, con las dos
bajas ya corregidas y remedidas, salvo lo listado abajo.

**No medido:** cámara real en navegador o móvil; capturas Android por `FLAG_SECURE`;
tableta y dispositivo físico Android; lectura en dispositivo de la interletra Android;
la e2e Android en tableta; lector de pantalla y Safari. Mientras tanto Android queda
**Parcial** y no se marca **Validado** ningún capítulo sin medición real.
