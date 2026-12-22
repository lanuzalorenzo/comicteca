namespace Comicteca.Application;

/// <summary>Lectura de la Biblioteca para la API. Solo lee: no crea ni modifica fichas.</summary>
public interface IBibliotecaReader
{
    Task<PaginaDeFichasBibliotecaDto> BuscarAsync(
        ConsultaDeBiblioteca consulta,
        CancellationToken cancellationToken = default);

    /// <summary>Indica si existe alguna ficha con ese EAN-13 normalizado.</summary>
    Task<bool> ExistePorCodigoAsync(string codigo, CancellationToken cancellationToken = default);

    /// <summary>Una ficha de Biblioteca, o <c>null</c> si el identificador no existe.</summary>
    Task<FichaBibliotecaDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken = default);
}
