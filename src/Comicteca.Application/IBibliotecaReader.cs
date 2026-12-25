namespace Comicteca.Application;

/// <summary>Lectura de la Biblioteca para la API. Solo lee: no crea ni modifica fichas.</summary>
public interface IBibliotecaReader
{
    Task<PaginaDeFichasBibliotecaDto> BuscarAsync(
        ConsultaDeBiblioteca consulta,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Busca una página y, si se pidió por código sin resultados, comprueba si el código
    /// existe en la Biblioteca; ambas lecturas comparten conexión.
    /// </summary>
    Task<ResultadoBusquedaBiblioteca> BuscarConExistenciaAsync(
        ConsultaDeBiblioteca consulta,
        CancellationToken cancellationToken = default);

    /// <summary>Una ficha de Biblioteca, o <c>null</c> si el identificador no existe.</summary>
    Task<FichaBibliotecaDto?> ObtenerAsync(Guid id, CancellationToken cancellationToken = default);
}
