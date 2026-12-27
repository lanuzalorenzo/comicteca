// Diálogos nativos del detalle: el elemento hace el foco, el Escape y el fondo.
window.comicteca = window.comicteca || {};

window.comicteca.abrirDialogo = (id) => {
    const dialogo = document.getElementById(id);
    if (dialogo && !dialogo.open) {
        dialogo.showModal();
    }
};

window.comicteca.cerrarDialogo = (id) => {
    const dialogo = document.getElementById(id);
    if (dialogo?.open) {
        dialogo.close();
    }
};

// Mantiene el foco dentro del diálogo modal mientras está abierto: Tab y
// Mayús+Tab recorren sus controles y no salen a la página ni al navegador.
document.addEventListener('keydown', (evento) => {
    if (evento.key !== 'Tab') {
        return;
    }

    const dialogo = document.querySelector('dialog[open]');
    if (!dialogo) {
        return;
    }

    const focusables = [...dialogo.querySelectorAll(
        'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])',
    )].filter((elemento) => elemento.getClientRects().length > 0);
    if (focusables.length === 0) {
        evento.preventDefault();
        dialogo.focus();
        return;
    }

    const primero = focusables[0];
    const ultimo = focusables[focusables.length - 1];
    const activo = document.activeElement;
    if (evento.shiftKey) {
        if (activo === primero || !dialogo.contains(activo)) {
            evento.preventDefault();
            ultimo.focus();
        }
    } else if (activo === ultimo || !dialogo.contains(activo)) {
        evento.preventDefault();
        primero.focus();
    }
});
