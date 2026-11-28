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
