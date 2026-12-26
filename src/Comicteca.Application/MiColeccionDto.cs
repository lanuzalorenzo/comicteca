namespace Comicteca.Application;

/// <summary>Ficha del catálogo con los dos estados de la cuenta.</summary>
public sealed record FichaConEstadoDto(
    Guid Id,
    Guid ObraId,
    string Titulo,
    Guid ColeccionId,
    string Coleccion,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan,
    bool Tengo,
    bool Leido);

/// <summary>Grupo de «Mi colección»: una obra y una editorial con sus recuentos.</summary>
public sealed record GrupoMiColeccionDto(
    Guid ObraId,
    string Titulo,
    string Editorial,
    int Tengo,
    int Leido,
    int Total);

/// <summary>Una página de «Mi colección» derivada de las asociaciones de la cuenta.</summary>
public sealed record PaginaDeMiColeccionDto(
    IReadOnlyList<GrupoMiColeccionDto> Grupos,
    int Pagina,
    int PorPagina,
    int Total,
    int TotalTengo,
    int TotalLeido,
    IReadOnlyList<string> Editoriales);

/// <summary>Detalle de una obra y editorial con todas las fichas del catálogo y sus estados.</summary>
public sealed record ObraMiColeccionDto(
    Guid ObraId,
    string Titulo,
    Guid ColeccionId,
    string Coleccion,
    string Editorial,
    IReadOnlyList<FichaConEstadoDto> Fichas);

/// <summary>Estados actuales de una ficha para la cuenta.</summary>
public sealed record EstadoCuentaDto(bool Tengo, bool Leido);
