using System.Text.Json.Serialization;

namespace Comicteca.Client;

/// <summary>Una serie con sus tomos, tal y como la devuelve la API.</summary>
public sealed record SerieDto(Guid Id, string Titulo, string Editorial, int?[] Numeros, TomoDto[] Tomos)
{
    public int Total => Numeros.Length;
}

/// <summary>Una página del listado con los totales de la colección y sus editoriales.</summary>
public sealed record PaginaDeSeriesDto(
    SerieDto[] Series,
    int Pagina,
    int PorPagina,
    int Total,
    int TotalSeries,
    int TotalTomos,
    string[] Editoriales)
{
    public static PaginaDeSeriesDto Vacia { get; } = new([], 1, Listado.PorPagina, 0, 0, 0, []);
}

/// <summary>
/// Un tomo de una serie. Sin número, es un tomo único. Los campos de catálogo
/// son de solo lectura y se derivan de la ficha de Biblioteca.
/// </summary>
public sealed record TomoDto(
    Guid Id,
    int? Numero,
    string? Edicion,
    Guid? FichaBibliotecaId = null,
    string? Titulo = null,
    string? Editorial = null,
    string? CodigoEan = null);

/// <summary>Tomo encontrado por código EAN y la serie a la que pertenece.</summary>
public sealed record TomoPorCodigoDto(TomoEncontradoDto Tomo, SerieResumenDto Serie);

/// <summary>Datos de lectura del tomo en la búsqueda por código.</summary>
public sealed record TomoEncontradoDto(Guid Id, string Codigo, int? Numero, string? Edicion);

/// <summary>Identidad mínima de la serie en la búsqueda por código.</summary>
public sealed record SerieResumenDto(Guid Id, string Titulo, string Editorial);

/// <summary>Alta de una serie.</summary>
public sealed record PeticionSerie(string? Titulo, string? Editorial);

/// <summary>Alta de un tomo: solo referencia una ficha de Biblioteca existente.</summary>
public sealed record PeticionTomo(Guid? FichaBibliotecaId);

/// <summary>Respuesta del alta: el identificador generado.</summary>
public sealed record RespuestaCreada(Guid Id);

/// <summary>Respuesta del alta que choca con una serie existente.</summary>
public sealed record RespuestaConflicto(string Mensaje);

/// <summary>
/// Fila en cuarentena tal y como la devuelve la API: datos heredados en solo
/// lectura, el código EAN/ISBN si lo traía y la marca fija «sin conciliar».
/// No es una ficha de Biblioteca ni un tomo de la colección.
/// </summary>
public sealed record FilaCuarentenaDto(
    Guid Id,
    string Serie,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? Codigo,
    string Marca);

/// <summary>
/// Metadatos de serialización generados en compilación. La web y el cliente
/// Android comparten el mismo contrato; el trimming de Android no puede
/// romper un tipo que ya está resuelto en el binario.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PaginaDeSeriesDto))]
[JsonSerializable(typeof(SerieDto))]
[JsonSerializable(typeof(TomoDto))]
[JsonSerializable(typeof(TomoPorCodigoDto))]
[JsonSerializable(typeof(TomoEncontradoDto))]
[JsonSerializable(typeof(SerieResumenDto))]
[JsonSerializable(typeof(PeticionSerie))]
[JsonSerializable(typeof(PeticionTomo))]
[JsonSerializable(typeof(RespuestaCreada))]
[JsonSerializable(typeof(RespuestaConflicto))]
[JsonSerializable(typeof(FilaCuarentenaDto[]))]
[JsonSerializable(typeof(FichaBibliotecaDto))]
[JsonSerializable(typeof(FichaBibliotecaDto[]))]
[JsonSerializable(typeof(PaginaDeFichasBibliotecaDto))]
[JsonSerializable(typeof(PeticionFichaBiblioteca))]
[JsonSerializable(typeof(ErrorImportacionBibliotecaDto))]
[JsonSerializable(typeof(ErrorImportacionBibliotecaDto[]))]
[JsonSerializable(typeof(ResultadoImportacionBibliotecaDto))]
[JsonSerializable(typeof(ResultadoAltaBibliotecaDto))]
public partial class ContextoJson : JsonSerializerContext;
