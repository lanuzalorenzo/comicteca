namespace Comicteca.Application;

/// <summary>
/// Escritura de los estados «Tengo» y «Leído» de una cuenta sobre una ficha del catálogo.
/// Cada par de booleanos es independiente; quitar las dos marcas elimina la asociación.
/// </summary>
public interface IEstadoCuentaWriter
{
    /// <summary>
    /// Guarda el estado de la ficha para la cuenta. Devuelve <c>null</c> si la ficha no
    /// existe en el catálogo. Un estado sin marcas elimina la asociación y responde con
    /// ambos booleanos a falso.
    /// </summary>
    Task<EstadoCuentaDto?> GuardarAsync(
        string cuentaId,
        Guid fichaBibliotecaId,
        bool tengo,
        bool leido,
        CancellationToken cancellationToken = default);
}
