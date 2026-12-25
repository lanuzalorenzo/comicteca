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
    public static Task<(string? Csv, Dictionary<string, string[]> Errores)> LeerPeticionAsync(
        HttpRequest request,
        CancellationToken cancellationToken) =>
        PeticionCsvApi.LeerAsync(request, "conciliación", cancellationToken);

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
