using System.Text.Json;
using System.Text.Json.Serialization;

namespace Comicteca.Api;

/// <summary>Alta de una serie desde la API.</summary>
public sealed record PeticionSerie(string? Titulo, string? Editorial);

/// <summary>
/// Alta de un tomo desde la API: solo referencia una ficha de Biblioteca existente.
/// El número, la edición y el código se derivan de la ficha y no se aceptan del cliente.
/// </summary>
public sealed record PeticionTomo(Guid? FichaBibliotecaId)
{
    /// <summary>Campos fuera del contrato: se rechazan en lugar de ignorarse.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? CamposExtra { get; init; }
}

/// <summary>
/// Alta o corrección de una ficha de Biblioteca. Solo admite los campos de la
/// ficha; cualquier campo ajeno se rechaza en lugar de ignorarse.
/// </summary>
public sealed record PeticionFichaBiblioteca(
    string? Coleccion,
    string? Titulo,
    string? Editorial,
    int? Numero,
    string? Edicion,
    string? CodigoEan)
{
    /// <summary>Campos fuera del contrato: se rechazan en lugar de ignorarse.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? CamposExtra { get; init; }
}

/// <summary>Respuesta del alta: el identificador generado.</summary>
public sealed record RespuestaCreada(Guid Id);

/// <summary>Respuesta del alta que choca con una serie existente.</summary>
public sealed record RespuestaConflicto(string Mensaje);
