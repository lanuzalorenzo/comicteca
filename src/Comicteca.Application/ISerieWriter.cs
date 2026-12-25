namespace Comicteca.Application;

/// <summary>Escritura de series y tomos. La validación vive en el dominio; aquí solo se orquesta la persistencia.</summary>
public interface ISerieWriter
{
    /// <summary>Crea una serie. Devuelve <c>null</c> si ya existe una con el mismo título y editorial.</summary>
    Task<Guid?> CrearSerieAsync(string titulo, string editorial, CancellationToken cancellationToken = default);

    /// <summary>Borra una serie y sus tomos. Devuelve <c>false</c> si no existe.</summary>
    Task<bool> BorrarSerieAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Añade un tomo enlazado a una ficha de Biblioteca existente. Distingue la ficha
    /// inexistente de la ficha que ya está vinculada a otro tomo y del código EAN ya
    /// presente en la colección.
    /// </summary>
    Task<AltaTomo> AgregarTomoAsync(Guid serieId, Guid fichaBibliotecaId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Añade a la colección un tomo enlazado a una ficha de Biblioteca, resolviendo
    /// o creando la serie por el título de la obra y la editorial de la ficha.
    /// </summary>
    Task<AltaTomo> AgregarTomoDeFichaAsync(Guid fichaBibliotecaId, CancellationToken cancellationToken = default);

    /// <summary>Borra un tomo de una serie. Devuelve <c>false</c> si no existe.</summary>
    Task<bool> BorrarTomoAsync(Guid serieId, Guid tomoId, CancellationToken cancellationToken = default);
}

public enum EstadoAltaTomo
{
    Creado,
    NoEncontrado,
    FichaDuplicada,
    CodigoDuplicado,
}

public sealed record AltaTomo(EstadoAltaTomo Estado, Guid? Id = null, Guid? SerieId = null);
