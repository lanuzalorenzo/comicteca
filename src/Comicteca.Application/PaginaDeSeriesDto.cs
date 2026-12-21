namespace Comicteca.Application;

/// <summary>Una página del listado, con los totales de la colección y las editoriales disponibles.</summary>
public sealed record PaginaDeSeriesDto(
    IReadOnlyList<SerieDto> Series,
    int Pagina,
    int TamanoPagina,
    int Total,
    int TotalSeries,
    int TotalTomos,
    IReadOnlyList<string> Editoriales);
