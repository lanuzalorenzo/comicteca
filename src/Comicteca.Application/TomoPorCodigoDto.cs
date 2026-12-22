namespace Comicteca.Application;

/// <summary>
/// Resultado de lectura de la búsqueda exacta por código EAN: el tomo de la
/// colección y su serie. No expone campos editables ni crea entidades.
/// </summary>
public sealed record TomoPorCodigoDto(TomoEncontradoDto Tomo, SerieResumenDto Serie);

/// <summary>Datos de lectura del tomo devuelto por la búsqueda por código.</summary>
public sealed record TomoEncontradoDto(Guid Id, string Codigo, int? Numero, string? Edicion);

/// <summary>Identidad mínima de la serie devuelta junto al tomo.</summary>
public sealed record SerieResumenDto(Guid Id, string Titulo, string Editorial);
