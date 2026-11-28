// Cierra el menú de cuenta con Escape o al pulsar fuera. <details> ya da el
// estado abierto y el foco; esto solo añade las dos salidas que faltan.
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
    if (abierto && !abierto.contains(evento.target)) {
        abierto.removeAttribute('open');
    }
});
