namespace Comicteca.Application;

/// <summary>
/// Ficha de Biblioteca en DTO de solo lectura: identifica la edición y su
/// contexto de obra y colección, sin exponer entidades ni campos editables de
/// la colección personal.
/// </summary>
public sealed record FichaBibliotecaDto(
    Guid Id,
    Guid ObraId,
    string Titulo,
    Guid ColeccionId,
    string Coleccion,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan);

/// <summary>Una página de resultados de la búsqueda de fichas de la Biblioteca.</summary>
public sealed record PaginaDeFichasBibliotecaDto(
    IReadOnlyList<FichaBibliotecaDto> Fichas,
    int Pagina,
    int PorPagina,
    int Total);

/// <summary>Resultado de buscar fichas y comprobar si el código pedido existe.</summary>
public sealed record ResultadoBusquedaBiblioteca(
    PaginaDeFichasBibliotecaDto Pagina,
    bool ExisteCodigo);
