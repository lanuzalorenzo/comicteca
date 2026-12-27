using System.Text.Json;
using System.Text.Json.Serialization;

namespace Comicteca.Api;

/// <summary>
/// Estados «Tengo» y «Leído» de una ficha del catálogo. Ambos son obligatorios;
/// cualquier campo ajeno se rechaza en lugar de ignorarse.
/// </summary>
public sealed record PeticionEstadoCuenta(bool? Tengo, bool? Leido)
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

/// <summary>Petición de sincronización manual de fuentes externas.</summary>
public sealed record PeticionSincronizarFuente(string? Alias)
{
    /// <summary>Campos fuera del contrato: se rechazan en lugar de ignorarse.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? CamposExtra { get; init; }
}

/// <summary>Resolución de un conflicto de sincronización pendiente.</summary>
public sealed record PeticionResolverConflicto(string? Accion, Guid? FichaId)
{
    /// <summary>Campos fuera del contrato: se rechazan en lugar de ignorarse.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? CamposExtra { get; init; }
}

/// <summary>Respuesta de conflicto con un motivo legible.</summary>
public sealed record RespuestaConflicto(string Mensaje);
