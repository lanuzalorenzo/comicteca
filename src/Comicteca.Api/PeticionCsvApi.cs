using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Comicteca.Api;

/// <summary>
/// Lee una petición cuyo contenido es un CSV: bien con Content-Type
/// <c>text/csv</c>/<c>text/plain</c>, bien como objeto JSON con un único campo
/// <c>csv</c>. Los errores se devuelven con las mismas claves que el resto de
/// validaciones de la API.
/// </summary>
public static class PeticionCsvApi
{
    public static async Task<(string? Csv, Dictionary<string, string[]> Errores)> LeerAsync(
        HttpRequest request,
        string nombre,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(nombre);

        using var lector = new StreamReader(request.Body, Encoding.UTF8);
        var cuerpo = await lector.ReadToEndAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return (null, []);
        }

        var contentType = request.ContentType ?? string.Empty;
        if (contentType.StartsWith("text/csv", StringComparison.OrdinalIgnoreCase)
            || contentType.StartsWith("text/plain", StringComparison.OrdinalIgnoreCase))
        {
            return (cuerpo, []);
        }

        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            var raiz = documento.RootElement;
            if (raiz.ValueKind == JsonValueKind.Null)
            {
                return (null, []);
            }

            if (raiz.ValueKind != JsonValueKind.Object)
            {
                return (null, new Dictionary<string, string[]>
                {
                    ["datos"] = ["El cuerpo debe ser un objeto JSON con el campo csv."],
                });
            }

            string? csv = null;
            var csvVisto = false;
            var camposExtra = new List<string>();
            var errores = new Dictionary<string, string[]>(StringComparer.Ordinal);

            foreach (var propiedad in raiz.EnumerateObject())
            {
                if (!string.Equals(propiedad.Name, "csv", StringComparison.OrdinalIgnoreCase))
                {
                    camposExtra.Add(propiedad.Name);
                    continue;
                }

                if (csvVisto)
                {
                    errores["csv"] = ["El campo csv aparece más de una vez."];
                    continue;
                }

                csvVisto = true;

                if (propiedad.Value.ValueKind == JsonValueKind.Null)
                {
                    csv = null;
                }
                else if (propiedad.Value.ValueKind == JsonValueKind.String)
                {
                    csv = propiedad.Value.GetString();
                }
                else
                {
                    errores["csv"] = ["El campo csv debe ser texto o null."];
                }
            }

            if (camposExtra.Count > 0)
            {
                var nombres = string.Join(", ", camposExtra.Order(StringComparer.Ordinal));
                errores["campos"] = [$"La {nombre} solo admite csv; no se admiten: {nombres}."];
            }

            return (csv, errores);
        }
        catch (JsonException)
        {
            return (null, new Dictionary<string, string[]>
            {
                ["datos"] = ["El cuerpo debe ser JSON válido o un CSV con Content-Type text/csv."],
            });
        }
    }
}
