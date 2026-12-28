// Limpia del navegador las credenciales del modo de autenticación anterior.
// Se ejecuta al arrancar, antes de montar la aplicación: al pasar a Entra ID
// no debe quedar la clave local, y al volver al modo local no deben quedar
// restos de MSAL en ningún almacén.
window.comictecaSesion = window.comictecaSesion || {};

window.comictecaSesion.limpiar = (modo) => {
    if (modo === 'EntraId') {
        try {
            window.localStorage.removeItem('comicteca.clave');
        } catch {
            // Un navegador con almacenamiento bloqueado no tiene clave que borrar.
        }
        return;
    }

    if (modo !== 'Local') {
        return;
    }

    const limpiarAlmacen = (almacen) => {
        const claves = [];
        for (let i = 0; i < almacen.length; i++) {
            const clave = almacen.key(i);
            if (clave && clave.startsWith('msal.')) {
                claves.push(clave);
            }
        }
        claves.forEach((clave) => almacen.removeItem(clave));
    };

    try {
        limpiarAlmacen(window.localStorage);
    } catch {
        // Almacenamiento bloqueado: no hay nada que limpiar.
    }
    try {
        limpiarAlmacen(window.sessionStorage);
    } catch {
        // Almacenamiento bloqueado: no hay nada que limpiar.
    }
};
