"""Shell de la identidad para una web nueva.

    from shell import Sitio

    sitio = Sitio(perfil="publica", estilos=["styles.css"], repo="https://…")
    html = sitio.pagina(
        titulo="…",
        descripcion="…",
        canonical="https://…/",
        nav=[
            ("index.html#perfil", "Perfil"),
            {"grupo": "Proyectos"},
            ("api.html", "API"),
            {"accion": "Buscar", "aria": "Buscar en el temario (Ctrl+K)",
             "datos": {"abrir-busqueda": ""}},
            {"accion": "Temario", "aria_controls": "arbol",
             "datos": {"abrir-arbol": ""}},
        ],
        arbol={"id": "arbol", "etiqueta": "Temario", "html": "<ul>…</ul>"},
        actual="api.html",
        contenido=cuerpo,
    )

Un consumidor con layout propio pasa `cuerpo` en lugar de `contenido` y añade
`head_extra`, `antes_cabecera`, `atributos_cuerpo` y `scripts`: los puntos de
extensión del marco, no una copia de la plantilla.

Solo biblioteca estándar. El perfil decide qué se emite: `publica` lleva datos
para compartir y enlace al código; `local` no los lleva y se declara `noindex`.
"""

from __future__ import annotations

import re
from pathlib import Path

PLANTILLA = Path(__file__).resolve().with_name("plantilla.tpl")

# Un bloque condicional: `<!-- perfil:local -->…<!-- /perfil:local -->` o
# `<!-- si:repo -->…<!-- /si:repo -->`.
BLOQUE = re.compile(
    r"^[ \t]*<!-- (perfil|si):([a-z_]+) -->\n?(.*?)^[ \t]*<!-- /\1:\2 -->[ \t]*\n?",
    re.S | re.M,
)

MARCADOR = re.compile(r"<!-- /?(?:perfil|si):")

TOKEN = re.compile(r"\{\{([a-z_]+)\}\}")

PERFILES = ("publica", "local")


class Sitio:
    """Compone páginas con la cabecera, el pie y los tokens de la marca."""

    def __init__(
        self,
        perfil: str = "publica",
        raiz: str = "",
        estilos: tuple[str, ...] | list[str] = (),
        version: str = "",
        repo: str = "",
        nota: str = "",
        recursos: str = "_identidad",
        plantilla: Path | str | None = None,
    ) -> None:
        if perfil not in PERFILES:
            raise ValueError(f"perfil desconocido: {perfil!r}; usa {' o '.join(PERFILES)}")
        self.perfil = perfil
        # La raíz se normaliza a una sola forma: vacía o terminada en barra.
        self.raiz = raiz if raiz in ("", "/") or raiz.endswith("/") else f"{raiz}/"
        self.estilos = list(estilos)
        self.version = version
        self.repo = repo
        self.nota = nota
        # Prefijo de los recursos de la capa: `_identidad` en un consumidor,
        # vacío cuando la preview se compone dentro del propio paquete.
        self.recursos = recursos.strip("/")
        self.plantilla = Path(plantilla) if plantilla else PLANTILLA

    # ── Piezas ────────────────────────────────────────────────────────
    def absoluta(self, href: str) -> str:
        """Aplica la raíz a una ruta relativa; deja intactas las absolutas y los anclas."""
        if href.startswith(("#", "/", "http://", "https://", "mailto:")):
            return href
        return f"{self.raiz}{href}"

    def _recurso(self, nombre: str) -> str:
        """Ruta de un recurso de la capa: `_identidad/nombre` o solo `nombre`."""
        prefijo = f"{self.recursos}/" if self.recursos else ""
        return f"{self.raiz}{prefijo}{nombre}"

    def estilos_html(self) -> str:
        lineas = []
        for href in self.estilos:
            destino = self.absoluta(href)
            consulta = f"?v={self.version}" if self.version and "?" not in destino else ""
            lineas.append(f'    <link rel="stylesheet" href="{destino}{consulta}">')
        return "\n".join(lineas)

    def nav_html(self, items, actual: str | None = None) -> str:
        lineas: list[str] = []
        grupo = False
        pendiente: str | None = None
        for item in items:
            if isinstance(item, dict) and "grupo" in item:
                if grupo:
                    lineas.append("        </div>")
                    grupo = False
                pendiente = item["grupo"]
                continue
            # Una acción no pertenece al grupo que agrupa enlaces: lo cierra y
            # queda fuera, para no anunciarla dentro de «Recursos» o similar.
            if isinstance(item, dict) and "accion" in item:
                if grupo:
                    lineas.append("        </div>")
                    grupo = False
                pendiente = None
                lineas.append(self._accion_html(item, "        "))
                continue
            if pendiente is not None and not grupo:
                lineas.append(
                    f'        <div class="site-nav-group" role="group" aria-label="{pendiente}">'
                )
                grupo = True
            sangria = "          " if grupo else "        "
            href, etiqueta = item
            if actual and actual != "index.html" and href.startswith("#"):
                href = f"index.html{href}"
            activo = (
                ' class="is-active" aria-current="page"'
                if self._es_actual(href, actual)
                else ""
            )
            href = self.absoluta(href)
            lineas.append(f'{sangria}<a href="{href}"{activo}>{etiqueta}</a>')
        if grupo:
            lineas.append("        </div>")
        return "\n".join(lineas)

    @staticmethod
    def _es_actual(href: str, actual: str | None) -> bool:
        """Marca la sección actual aunque el enlace sea absoluto o lleve ancla."""
        if not actual:
            return False
        if href == actual:
            return True
        ruta = href.split("#", 1)[0].split("?", 1)[0]
        if actual == "index.html" and ruta in ("", "/"):
            return True
        return bool(ruta) and (ruta == actual or ruta.endswith("/" + actual))

    def _accion_html(self, item: dict, sangria: str) -> str:
        """Un botón de la nav: el consumidor lo engancha con sus `data-*`.

        No es un enlace: abre un panel o una paleta y por eso se anuncia como
        botón. `aria_controls` apunta al panel y `aria_expanded` empieza cerrado.
        """
        atributos = [
            'type="button"',
            f'class="{item.get("clase", "nav-accion")}"',
        ]
        if item.get("aria"):
            atributos.append(f'aria-label="{item["aria"]}"')
        if item.get("aria_controls"):
            atributos.append(f'aria-controls="{item["aria_controls"]}"')
            atributos.append(
                f'aria-expanded="{str(bool(item.get("aria_expanded", False))).lower()}"'
            )
        for nombre, valor in item.get("datos", {}).items():
            atributos.append(
                f"data-{nombre}" if valor in (None, "") else f'data-{nombre}="{valor}"'
            )
        return f'{sangria}<button {" ".join(atributos)}>{item["accion"]}</button>'

    def arbol_html(self, arbol) -> str:
        """Segundo árbol de navegación: un `<nav>` propio que rellena el consumidor.

        Se emite oculto por defecto; el botón de la nav lo abre con
        `aria-controls` y `menu.js` se encarga de `hidden`, `aria-expanded` y del
        foco. El consumidor solo aporta los enlaces del árbol.
        """
        if not arbol:
            return ""
        if isinstance(arbol, str):
            return arbol
        identificador = arbol.get("id", "arbol")
        etiqueta = arbol.get("etiqueta", "Contenido")
        clase = arbol.get("clase", "site-arbol")
        oculto = " hidden" if arbol.get("oculto", True) else ""
        return (
            f'    <nav class="{clase}" id="{identificador}" aria-label="{etiqueta}"{oculto}>\n'
            '      <button type="button" class="site-arbol-cerrar" data-cerrar-arbol'
            f' aria-label="Cerrar {etiqueta}">Cerrar</button>\n'
            f'{arbol.get("html", "")}\n'
            "    </nav>"
        )

    def og_meta(self, titulo: str, descripcion: str, canonical: str, tipo: str,
                imagen: str = "", imagen_alt: str = "") -> str:
        lineas = [
            f'    <meta property="og:type" content="{tipo}">',
            '    <meta property="og:locale" content="es_ES">',
            f'    <meta property="og:title" content="{titulo}">',
            f'    <meta property="og:description" content="{descripcion}">',
        ]
        if canonical:
            lineas.append(f'    <meta property="og:url" content="{canonical}">')
        if imagen:
            lineas.append(f'    <meta property="og:image" content="{imagen}">')
            lineas.append('    <meta property="og:image:width" content="1200">')
            lineas.append('    <meta property="og:image:height" content="630">')
            if imagen_alt:
                lineas.append(f'    <meta property="og:image:alt" content="{imagen_alt}">')
        lineas += [
            '    <meta name="twitter:card" content="summary_large_image">',
            f'    <meta name="twitter:title" content="{titulo}">',
            f'    <meta name="twitter:description" content="{descripcion}">',
        ]
        if canonical:
            lineas.append(f'    <meta name="twitter:url" content="{canonical}">')
        if imagen:
            lineas.append(f'    <meta name="twitter:image" content="{imagen}">')
        return "\n".join(lineas)

    # ── Página ────────────────────────────────────────────────────────
    def pagina(self, **campos) -> str:
        if "titulo" not in campos or not ("contenido" in campos or "cuerpo" in campos):
            raise TypeError("pagina() necesita `titulo` y `contenido` o `cuerpo`")

        titulo = campos.pop("titulo")
        contenido = campos.pop("contenido", None)
        cuerpo = campos.pop("cuerpo", None)
        if contenido is not None and cuerpo is not None:
            raise TypeError("pagina() acepta `contenido` o `cuerpo`, no los dos")
        if cuerpo is None:
            if contenido is None:
                raise TypeError("pagina() necesita `contenido` o `cuerpo`")
            cuerpo = f'    <main id="contenido">\n{contenido}\n    </main>'
        descripcion = campos.pop("descripcion", "")
        canonical = campos.pop("canonical", "")
        nav = campos.pop("nav", ())
        actual = campos.pop("actual", None)
        arbol = campos.pop("arbol", None)
        imagen = campos.pop("imagen", "")
        imagen_alt = campos.pop("imagen_alt", "")
        tipo = campos.pop("og_tipo", "website")
        # Sin `inicio`, la marca vuelve a la portada del propio sitio. Quien
        # viva en la raíz del dominio o quiera otro destino lo pasa explícito.
        if "inicio" in campos:
            inicio = campos.pop("inicio")
        elif actual in (None, "index.html"):
            inicio = "#inicio"
        else:
            inicio = f"{self.raiz}index.html"
        arriba = campos.pop("arriba", "#contenido")
        head_extra = campos.pop("head_extra", "")
        scripts = campos.pop("scripts", "")
        atributos_cuerpo = campos.pop("atributos_cuerpo", "")
        antes_cabecera = campos.pop("antes_cabecera", "")
        marca_svg = campos.pop("marca_svg", self._recurso("marca-tile.svg"))
        menu_js = campos.pop(
            "menu_js",
            self._recurso("menu.js") + (f"?v={self.version}" if self.version else ""),
        )

        relleno = {
            "titulo": titulo,
            "descripcion": descripcion,
            "canonical": canonical,
            "og_meta": self.og_meta(
                campos.pop("og_titulo", titulo),
                campos.pop("og_descripcion", descripcion),
                canonical, tipo, imagen, imagen_alt,
            ),
            "estilos": self.estilos_html(),
            "nav": self.nav_html(nav, actual),
            "arbol": self.arbol_html(arbol),
            "cuerpo": cuerpo,
            "inicio": inicio,
            "arriba": arriba,
            "head_extra": head_extra,
            "scripts": scripts,
            "atributos_cuerpo": atributos_cuerpo,
            "antes_cabecera": antes_cabecera,
            "marca_svg": marca_svg,
            "menu_js": menu_js,
            "repo": self.repo if self.perfil == "publica" else "",
            "pie_nota": self.nota,
        }
        relleno.update(campos)

        plantilla = self.plantilla.read_text(encoding="utf-8")
        html = self._bloques(plantilla, relleno)
        for nombre, valor in relleno.items():
            html = html.replace("{{" + nombre + "}}", str(valor))

        faltan = sorted(set(TOKEN.findall(html)))
        if faltan:
            raise SystemExit(
                "shell: campos sin resolver: " + ", ".join(faltan)
            )
        if MARCADOR.search(html):
            raise SystemExit("shell: marcador de bloque sin cerrar o mal escrito")
        return html

    def _bloques(self, plantilla: str, campos: dict) -> str:
        def resolver(match: re.Match) -> str:
            clase, nombre, cuerpo = match.group(1), match.group(2), match.group(3)
            if clase == "perfil":
                return cuerpo if nombre == self.perfil else ""
            return cuerpo if campos.get(nombre) else ""

        while True:
            nuevo = BLOQUE.sub(resolver, plantilla)
            if nuevo == plantilla:
                return nuevo
            plantilla = nuevo
