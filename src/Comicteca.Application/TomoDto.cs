namespace Comicteca.Application;

/// <summary>
/// Un tomo con su identidad y los campos de catálogo de solo lectura derivados
/// de la ficha de Biblioteca; los heredados sin ficha solo exponen su número y
/// edición heredados.
/// </summary>
public sealed record TomoDto(
    Guid Id,
    int? Numero,
    string? Edicion,
    Guid? FichaBibliotecaId = null,
    string? Titulo = null,
    string? Editorial = null,
    string? CodigoEan = null);
