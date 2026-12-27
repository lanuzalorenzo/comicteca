// Cierra el menú de cuenta con Escape, al pulsar fuera o al elegir una acción.
// <details> ya da el estado abierto y el foco; esto añade el cierre al navegar
// sin recargar y las salidas que faltan.
document.addEventListener('keydown', (evento) => {
    if (evento.key !== 'Escape') {
        return;
    }

    const abierto = document.querySelector('details.cuenta[open]');
    if (!abierto) {
        return;
    }

    abierto.removeAttribute('open');
    abierto.querySelector('summary')?.focus();
});

document.addEventListener('click', (evento) => {
    const abierto = document.querySelector('details.cuenta[open]');
    if (!abierto) {
        return;
    }

    const eligeAccion = evento.target.closest('.cuenta-menu a, .cuenta-menu button');
    if (!abierto.contains(evento.target) || eligeAccion) {
        abierto.removeAttribute('open');
    }
});
