using Comicteca.Application;
using Comicteca.Domain;
using Cliente = Comicteca.Client;

namespace Comicteca.Api;

/// <summary>
/// Valida y prepara la consulta de la Biblioteca. La normalización del código
/// es la del contrato compartido, la misma que usa la búsqueda de tomos.
/// </summary>
public static class ConsultaDeBibliotecaApi
{
    public static (ConsultaDeBiblioteca? Consulta, Dictionary<string, string[]> Errores) Crear(
        int? pagina,
        int? porPagina,
        string? codigo,
        string? titulo,
        string? coleccion,
        string? editorial,
        int? numero)
    {
        var errores = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string? codigoNormalizado = null;

        if (codigo is not null)
        {
            var normalizado = Cliente.Validacion.NormalizarCodigo(codigo);
            if (!normalizado.EsValido)
            {
                errores["codigo"] = [normalizado.Error!];
            }
            else
            {
                codigoNormalizado = normalizado.Codigo;
            }
        }

        if (numero is <= 0)
        {
            errores["numero"] = ["El número debe ser positivo."];
        }

        ValidarLongitud(titulo, "titulo", ObraBiblioteca.TituloMaximo, "El título", errores);
        ValidarLongitud(coleccion, "coleccion", ColeccionBiblioteca.NombreMaximo, "La colección", errores);
        ValidarLongitud(editorial, "editorial", FichaBiblioteca.EditorialMaxima, "La editorial", errores);

        if (errores.Count > 0)
        {
            return (null, errores);
        }

        return (
            ConsultaDeBiblioteca.Crear(
                pagina,
                porPagina,
                codigoNormalizado,
                titulo,
                coleccion,
                editorial,
                numero),
            errores);
    }

    private static void ValidarLongitud(
        string? valor,
        string campo,
        int maximo,
        string nombre,
        Dictionary<string, string[]> errores)
    {
        if (valor is not null && valor.Trim().Length > maximo)
        {
            errores[campo] = [$"{nombre} no puede superar los {maximo} caracteres."];
        }
    }
}
