using System.Text.Json;
using Comicteca.Web.Models;

namespace Comicteca.Web;

/// <summary>Formato y errores compartidos por el listado y el detalle.</summary>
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

    public static async Task<string> LeerErrorAsync(HttpResponseMessage respuesta)
    {
        try
        {
            using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var raiz = documento.RootElement;

            if (raiz.TryGetProperty("errors", out var errores) && errores.ValueKind == JsonValueKind.Object)
            {
                var mensajes = errores
                    .EnumerateObject()
                    .SelectMany(propiedad => propiedad.Value.EnumerateArray())
                    .Select(mensaje => mensaje.GetString())
                    .Where(mensaje => !string.IsNullOrWhiteSpace(mensaje));

                var texto = string.Join(" ", mensajes);
                if (texto.Length > 0)
                {
                    return texto;
                }
            }

            foreach (var propiedad in (string[])["mensaje", "detail", "title"])
            {
                if (raiz.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String)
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
}
