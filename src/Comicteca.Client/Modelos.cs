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
    int TamanoPagina,
    int Total,
    int TotalSeries,
    int TotalTomos,
    string[] Editoriales)
{
    public static PaginaDeSeriesDto Vacia { get; } = new([], 1, Listado.TamanoPagina, 0, 0, 0, []);
}

/// <summary>Un tomo de una serie. Sin número, es un tomo único.</summary>
public sealed record TomoDto(Guid Id, int? Numero, string? Edicion);

/// <summary>Alta de una serie.</summary>
public sealed record PeticionSerie(string? Titulo, string? Editorial);

/// <summary>Alta de un tomo.</summary>
public sealed record PeticionTomo(int? Numero, string? Edicion);

/// <summary>Respuesta del alta: el identificador generado.</summary>
public sealed record RespuestaCreada(Guid Id);

/// <summary>Respuesta del alta que choca con una serie existente.</summary>
public sealed record RespuestaConflicto(string Mensaje);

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
[JsonSerializable(typeof(PeticionSerie))]
[JsonSerializable(typeof(PeticionTomo))]
[JsonSerializable(typeof(RespuestaCreada))]
[JsonSerializable(typeof(RespuestaConflicto))]
public partial class ContextoJson : JsonSerializerContext;
