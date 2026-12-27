namespace Comicteca.Application;

/// <summary>
/// Lectura de «Mi colección» derivada del catálogo y de las asociaciones de una cuenta.
/// No modifica el catálogo ni expone altas libres.
/// </summary>
public interface IMiColeccionReader
{
    Task<PaginaDeMiColeccionDto> ListarAsync(
        string cuentaId,
        ConsultaMiColeccion consulta,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Devuelve una obra y editorial con todas sus fichas del catálogo y sus estados,
    /// o <c>null</c> si la obra o la editorial no existen en el catálogo.
    /// </summary>
    Task<ObraMiColeccionDto?> ObtenerObraAsync(
        string cuentaId,
        Guid obraId,
        string editorial,
        CancellationToken cancellationToken = default);

    /// <summary>Busca una ficha por EAN-13 normalizado con los estados de la cuenta.</summary>
    Task<FichaConEstadoDto?> BuscarPorCodigoAsync(
        string cuentaId,
        string codigo,
        CancellationToken cancellationToken = default);
}
