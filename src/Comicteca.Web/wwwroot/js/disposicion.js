// Ayuda de disposición para el arranque de las pantallas: el panel de filtros
// de «Mi colección» empieza abierto en escritorio y plegado en móvil. Solo
// consulta la media query; no guarda estado ni toca el DOM.
window.comictecaEsEscritorio = () =>
  window.matchMedia('(min-width: 64rem)').matches;
