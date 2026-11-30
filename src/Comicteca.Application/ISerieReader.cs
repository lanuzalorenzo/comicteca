namespace Comicteca.Application;

/// <summary>Lectura de series para la API.</summary>
public interface ISerieReader
{
    Task<IReadOnlyList<SerieDto>> ListarAsync(CancellationToken cancellationToken = default);

    /// <summary>Una serie con sus tomos, o <c>null</c> si el identificador no existe.</summary>
    Task<SerieDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken = default);
}
