using System.Text;
using System.Text.Json;
using Comicteca.Application;
using Comicteca.Infrastructure;
using Cliente = Comicteca.Client;
using Microsoft.AspNetCore.Http;

namespace Comicteca.Api;

/// <summary>
/// Traduce la petición de conciliación —CSV tal cual o un objeto JSON con
/// <c>csv</c>— y sus errores al formato de validación del resto de la API.
/// </summary>
public static class ConciliacionApi
{
    public static async Task<(string? Csv, Dictionary<string, string[]> Errores)> LeerPeticionAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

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
                errores["campos"] = [$"La conciliación solo admite csv; no se admiten: {nombres}."];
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

    public static (IReadOnlyList<FilaConciliacion>? Filas, Dictionary<string, string[]> Errores) PrepararFilas(
        string? contenidoCsv)
    {
        if (string.IsNullOrWhiteSpace(contenidoCsv))
        {
            return ([], []);
        }

        var lectura = LectorCsvColeccion.Leer(contenidoCsv);
        if (lectura.Errores.Count > 0)
        {
            return (null, AErrores(lectura.Errores));
        }

        var filas = new List<FilaConciliacion>(lectura.Filas.Count);
        var errores = new List<ErrorConciliacion>();

        foreach (var fila in lectura.Filas)
        {
            string? codigo = null;
            if (!string.IsNullOrWhiteSpace(fila.Codigo))
            {
                var normalizado = Cliente.Validacion.NormalizarCodigo(fila.Codigo);
                if (!normalizado.EsValido)
                {
                    errores.Add(new ErrorConciliacion(fila.Fila, "Codigo", normalizado.Error!));
                }
                else
                {
                    codigo = normalizado.Codigo;
                }
            }

            filas.Add(new FilaConciliacion(
                fila.Fila,
                fila.Serie,
                fila.Editorial,
                fila.Numero,
                fila.Edicion,
                codigo));
        }

        return errores.Count > 0
            ? (null, AErrores(errores))
            : (filas, []);
    }

    public static Microsoft.AspNetCore.Http.HttpResults.ValidationProblem AProblema(
        IReadOnlyList<ErrorConciliacion> errores) =>
        TypedResults.ValidationProblem(AErrores(errores));

    private static Dictionary<string, string[]> AErrores(IReadOnlyList<ErrorConciliacion> errores)
    {
        var diccionario = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var error in errores)
        {
            var campo = ClaveCampo(error.Campo);
            if (!diccionario.TryGetValue(campo, out var mensajes))
            {
                mensajes = [];
                diccionario[campo] = mensajes;
            }

            mensajes.Add(error.Fila > 0 ? $"Fila {error.Fila}: {error.Motivo}" : error.Motivo);
        }

        return diccionario.ToDictionary(
            par => par.Key,
            par => par.Value.ToArray(),
            StringComparer.Ordinal);
    }

    private static string ClaveCampo(string campo) =>
        campo.Length == 0 ? campo : char.ToLowerInvariant(campo[0]) + campo[1..];
}
