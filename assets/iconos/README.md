# Icono del repositorio

El SVG de este directorio, `comicteca.svg`, se usa en la cabecera del README.

- Glifo: la C de la aplicación, rellena en blanco.
- Formato: 64×64, `rx=16`, fondo navy con degradado (`#07131e` → `#0e2a47`), borde cian sólido de 2 px (`#38bdf8`) y glifo blanco (`#f8fafc`) en una caja de 44×44. El icono lleva su propio fondo, así que se lee igual sobre GitHub claro y oscuro.

## Relación con el icono de la aplicación

El SVG de 64 se queda para la cabecera del README. El icono de la aplicación (`src/Comicteca.Web/wwwroot/icono.svg`) es la misma baldosa a 1024: fondo con degradado (`#07131e` → `#0e2a47`), borde cian de 2 px escalado y el mismo glifo blanco (`#f8fafc`). No hay diferencia de color ni de forma, solo de tamaño y de formato.

Los PNG de la instalación —`icon-192.png`, `icon-512.png`, `icon-512-maskable.png` y `apple-touch-icon.png`— se generan desde `icono.svg`, así que la aplicación instalada y el lanzador llevan la misma baldosa que el SVG de 64. La variante maskable va a sangre, sin el borde cian, para que la máscara del lanzador no lo recorte; la de Apple va cuadrada y opaca, sin esquinas transparentes.

El icono adaptativo de Android usa el mismo glifo blanco sobre el fondo con degradado (`appicon.svg` y `appiconfg.svg`), con el glifo dentro de la zona segura, y el splash también va en blanco (`splash.svg`).
