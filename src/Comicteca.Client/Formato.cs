using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Comicteca.Client;

/// <summary>Rutas de la API, compartidas por la web y el cliente Android.</summary>
public static class ApiRutas
{
    public const string Series = "api/series";
    public const string Cuarentena = "api/cuarentena";
    public const string Salud = "health";

    public static string Serie(Guid id) => $"{Series}/{id}";

    public static string Tomos(Guid serieId) => $"{Serie(serieId)}/tomos";

    public static string Tomo(Guid serieId, Guid tomoId) => $"{Tomos(serieId)}/{tomoId}";

    public static string TomoPorCodigo(string codigo) =>
        $"api/tomos/por-codigo/{Uri.EscapeDataString(codigo)}";

    public static string Listado(
        int pagina,
        string? texto = null,
        string? editorial = null,
        int porPagina = Comicteca.Client.Listado.PorPagina)
    {
        var partes = new List<string>
        {
            $"pagina={Math.Max(1, pagina)}",
            $"porPagina={Math.Clamp(porPagina, 1, Comicteca.Client.Listado.PorPaginaMaximo)}",
        };

        if (!string.IsNullOrWhiteSpace(texto))
        {
            partes.Add($"texto={Uri.EscapeDataString(texto.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(editorial))
        {
            partes.Add($"editorial={Uri.EscapeDataString(editorial.Trim())}");
        }

        return $"{Series}?{string.Join('&', partes)}";
    }
}

/// <summary>Formato de la colección, compartido por las dos interfaces.</summary>
public static class Formato
{
    public static string Texto(SerieDto serie)
    {
        if (serie.Total == 0)
        {
            return "Sin tomos";
        }

        var numeros = serie.Numeros
            .Where(numero => numero.HasValue)
            .Select(numero => numero!.Value)
            .ToList();

        if (numeros.Count == 0)
        {
            return serie.Total == 1 ? "1 tomo" : $"{serie.Total} tomos sin numerar";
        }

        if (numeros.Count != serie.Total)
        {
            return $"{serie.Total} tomos";
        }

        if (numeros.Count == 1)
        {
            return "1 tomo";
        }

        var contiguos = numeros.Count == numeros[^1] - numeros[0] + 1;
        return contiguos
            ? $"{numeros.Count} tomos · {numeros[0]}–{numeros[^1]}"
            : $"{numeros.Count} tomos: {string.Join(", ", numeros)}";
    }

    public static string EtiquetaTomo(TomoDto tomo)
    {
        var etiqueta = tomo.Numero is null ? "Tomo único" : $"Tomo {tomo.Numero}";
        return string.IsNullOrWhiteSpace(tomo.Edicion) ? etiqueta : $"{etiqueta} · {tomo.Edicion}";
    }

    /// <summary>Lee ProblemDetails sin exponer el cuerpo ni registrarlo.</summary>
    public static async Task<string> LeerErrorAsync(HttpResponseMessage respuesta)
    {
        try
        {
            using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var raiz = documento.RootElement;

            if (raiz.ValueKind == JsonValueKind.Object &&
                raiz.TryGetProperty("errors", out var errores) &&
                errores.ValueKind == JsonValueKind.Object)
            {
                var mensajes = errores
                    .EnumerateObject()
                    .SelectMany(propiedad => propiedad.Value.EnumerateArray())
                    .Select(mensaje => mensaje.GetString())
                    .Where(mensaje => !string.IsNullOrWhiteSpace(mensaje))
                    .ToArray();

                var texto = string.Join(" ", mensajes);
                if (texto.Length > 0)
                {
                    return texto;
                }
            }

            foreach (var propiedad in (string[])["mensaje", "detail", "title"])
            {
                if (raiz.ValueKind == JsonValueKind.Object &&
                    raiz.TryGetProperty(propiedad, out var valor) &&
                    valor.ValueKind == JsonValueKind.String)
                {
                    var texto = valor.GetString();
                    if (!string.IsNullOrWhiteSpace(texto))
                    {
                        return texto;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // El cuerpo no era JSON: se usa el código de estado.
        }

        return $"Error {(int)respuesta.StatusCode}.";
    }

    /// <summary>Página del listado con la serialización de origen compartida.</summary>
    public static JsonTypeInfo<PaginaDeSeriesDto> PaginaDeSeries => ContextoJson.Default.PaginaDeSeriesDto;

    /// <summary>Una serie con la serialización de origen compartida.</summary>
    public static JsonTypeInfo<SerieDto> SerieUnica => ContextoJson.Default.SerieDto;

    /// <summary>Listado de cuarentena con la serialización de origen compartida.</summary>
    public static JsonTypeInfo<FilaCuarentenaDto[]> Cuarentena => ContextoJson.Default.FilaCuarentenaDtoArray;
}
