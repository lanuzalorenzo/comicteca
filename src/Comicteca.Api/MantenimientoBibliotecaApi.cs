using Comicteca.Application;
using Comicteca.Infrastructure;
using Cliente = Comicteca.Client;
using Microsoft.AspNetCore.Http;

namespace Comicteca.Api;

/// <summary>
/// Traduce las peticiones de mantenimiento de la Biblioteca al contrato de la
/// aplicación. Normaliza el código EAN con la regla compartida y presenta los
/// errores con claves camelCase, como el resto de la API.
/// </summary>
public static class MantenimientoBibliotecaApi
{
    public static (EntradaFichaBiblioteca? Entrada, Dictionary<string, string[]> Errores) PrepararFicha(
        PeticionFichaBiblioteca peticion)
    {
        ArgumentNullException.ThrowIfNull(peticion);

        var errores = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string? codigoEan = null;

        if (!string.IsNullOrWhiteSpace(peticion.CodigoEan))
        {
            var normalizado = Cliente.Validacion.NormalizarCodigo(peticion.CodigoEan);
            if (!normalizado.EsValido)
            {
                errores["codigoEan"] = [normalizado.Error!];
            }
            else
            {
                codigoEan = normalizado.Codigo;
            }
        }

        if (peticion.CamposExtra is { Count: > 0 })
        {
            var campos = string.Join(", ", peticion.CamposExtra.Keys.Order(StringComparer.Ordinal));
            errores["campos"] =
            [
                $"La ficha solo admite coleccion, titulo, editorial, numero, edicion y codigoEan; no se admiten: {campos}."
            ];
        }

        if (errores.Count > 0)
        {
            return (null, errores);
        }

        return (
            new EntradaFichaBiblioteca(
                peticion.Coleccion,
                peticion.Titulo,
                peticion.Editorial,
                peticion.Numero,
                peticion.Edicion,
                codigoEan),
            errores);
    }

    public static (IReadOnlyList<FilaImportacionBiblioteca>? Filas, Dictionary<string, string[]> Errores) PrepararImportacion(
        string? contenidoCsv)
    {
        var lectura = LectorCsvBiblioteca.Leer(contenidoCsv ?? string.Empty);
        if (lectura.Errores.Count > 0)
        {
            return (null, AErrores(lectura.Errores));
        }

        var filas = new List<FilaImportacionBiblioteca>(lectura.Filas.Count);
        var errores = new List<ErrorImportacionBiblioteca>();

        foreach (var fila in lectura.Filas)
        {
            string? codigoEan = null;
            if (!string.IsNullOrWhiteSpace(fila.CodigoEan))
            {
                var normalizado = Cliente.Validacion.NormalizarCodigo(fila.CodigoEan);
                if (!normalizado.EsValido)
                {
                    errores.Add(new ErrorImportacionBiblioteca(fila.Fila, "CodigoEan", normalizado.Error!));
                }
                else
                {
                    codigoEan = normalizado.Codigo;
                }
            }

            filas.Add(fila with { CodigoEan = codigoEan });
        }

        return errores.Count > 0
            ? (null, AErrores(errores))
            : (filas, []);
    }

    public static Dictionary<string, string[]> AErrores(IReadOnlyList<ErrorImportacionBiblioteca> errores)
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
