// Menú de la cabecera compartida. Sin dependencias y sin estado propio.
// El botón anuncia «Abrir menú» o «Cerrar menú», el foco entra en el menú al
// abrirlo, se queda dentro mientras está abierto y vuelve al botón al cerrarlo.
// También abre y cierra el segundo árbol (`data-abrir-arbol` + `aria-controls`).
(() => {
  const enfocables = (contenedor) => [
    ...contenedor.querySelectorAll(
      "a[href], button:not([disabled]), input:not([disabled]), [tabindex]:not([tabindex='-1'])"
    ),
  ];

  // ── Menú principal en móvil ─────────────────────────────────────────
  const boton = document.querySelector(".menu-toggle");
  const nav = document.getElementById("site-nav");
  let cerrarMenu = () => {};
  if (boton && nav) {
    const rotulo = boton.querySelector(".sr-only");
    const abierto = () => boton.getAttribute("aria-expanded") === "true";
    const rotular = (estaAbierto) => {
      if (rotulo) rotulo.textContent = estaAbierto ? "Cerrar menú" : "Abrir menú";
    };
    const cerrar = (devolverFoco = false) => {
      boton.setAttribute("aria-expanded", "false");
      nav.classList.remove("is-open");
      document.documentElement.classList.remove("menu-open");
      rotular(false);
      if (devolverFoco) boton.focus();
    };
    cerrarMenu = cerrar;
    const abrir = () => {
      boton.setAttribute("aria-expanded", "true");
      nav.classList.add("is-open");
      document.documentElement.classList.add("menu-open");
      rotular(true);
      const primero = enfocables(nav)[0];
      if (primero) primero.focus();
    };

    boton.addEventListener("click", () => (abierto() ? cerrar() : abrir()));
    nav.addEventListener("click", (evento) => {
      if (evento.target.closest("a")) cerrar();
    });
    // El foco no sale del menú mientras está abierto: Tab y Mayús+Tab dan la
    // vuelta en sus enlaces.
    nav.addEventListener("keydown", (evento) => {
      if (!abierto() || evento.key !== "Tab") return;
      const lista = enfocables(nav);
      if (lista.length === 0) return;
      const primero = lista[0];
      const ultimo = lista[lista.length - 1];
      if (!nav.contains(document.activeElement)) {
        evento.preventDefault();
        primero.focus();
      } else if (evento.shiftKey && document.activeElement === primero) {
        evento.preventDefault();
        ultimo.focus();
      } else if (!evento.shiftKey && document.activeElement === ultimo) {
        evento.preventDefault();
        primero.focus();
      }
    });
    document.addEventListener("keydown", (evento) => {
      if (evento.key === "Escape" && abierto()) {
        cerrar();
        boton.focus();
      }
    });
    window.addEventListener("resize", () => {
      if (window.innerWidth > 850) cerrar();
    });
  }

  // ── Segundo árbol ───────────────────────────────────────────────────
  // El consumidor pone el botón con `data-abrir-arbol` y `aria-controls`; la
  // shell emite el `<nav>` oculto. Aquí se abre, se cierra y se mueve el foco.
  document.querySelectorAll("[data-abrir-arbol]").forEach((disparador) => {
    const id = disparador.getAttribute("aria-controls");
    const panel = id ? document.getElementById(id) : null;
    if (!panel) return;
    const abiertoArbol = () => disparador.getAttribute("aria-expanded") === "true";
    const cerrarArbol = (devolverFoco = false) => {
      panel.hidden = true;
      disparador.setAttribute("aria-expanded", "false");
      if (devolverFoco) {
        // En móvil el disparador vive en el menú ya cerrado: el foco vuelve al
        // botón del menú, que es el control visible.
        if (disparador.offsetParent !== null) disparador.focus();
        else if (boton) boton.focus();
      }
    };
    const abrirArbol = () => {
      panel.hidden = false;
      disparador.setAttribute("aria-expanded", "true");
      const primero = panel.querySelector("a[href]") || enfocables(panel)[0];
      if (primero) primero.focus();
    };
    panel.querySelectorAll("[data-cerrar-arbol]").forEach((cerrar) =>
      cerrar.addEventListener("click", () => cerrarArbol(true))
    );

    disparador.addEventListener("click", () => {
      if (abiertoArbol()) {
        cerrarArbol();
        return;
      }
      // En móvil el menú tapa el árbol: se cierra antes de abrirlo.
      if (nav && nav.classList.contains("is-open")) cerrarMenu();
      abrirArbol();
    });
    panel.addEventListener("keydown", (evento) => {
      if (evento.key === "Escape") {
        // Cierra solo el árbol: si el menú principal está abierto, su Escape
        // se queda para el siguiente pulse y el foco vuelve al disparador.
        evento.preventDefault();
        evento.stopPropagation();
        cerrarArbol(true);
      }
    });
  });
})();
