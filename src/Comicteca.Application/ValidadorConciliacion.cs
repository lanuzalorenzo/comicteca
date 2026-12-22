using System.Globalization;
using Comicteca.Domain;

namespace Comicteca.Application;

/// <summary>Fila de conciliación ya validada y con el número y el código normalizados.</summary>
public sealed record FilaConciliacionValidada(
    int Fila,
    string Serie,
    string Editorial,
    int? Numero,
    string? Edicion,
    string? Codigo);

/// <summary>Resultado de validar un lote de filas de conciliación antes de tocar la base.</summary>
public sealed record ResultadoValidacionConciliacion(
    IReadOnlyList<FilaConciliacionValidada> Filas,
    IReadOnlyList<ErrorConciliacion> Errores)
{
    public bool EsValida => Errores.Count == 0;
}

/// <summary>
/// Valida las filas del CSV de conciliación sin tocar la base de datos: campos
/// obligatorios, longitudes del modelo, número entero positivo y código EAN-13 ya
/// normalizado. La normalización de ISBN/EAN de la entrada la hace la API con el
/// contrato compartido antes de llegar aquí.
/// </summary>
public static class ValidadorConciliacion
{
    public static ResultadoValidacionConciliacion Validar(IReadOnlyList<FilaConciliacion> filas)
    {
        ArgumentNullException.ThrowIfNull(filas);

        var errores = new List<ErrorConciliacion>();
        var validadas = new List<FilaConciliacionValidada>(filas.Count);

        foreach (var fila in filas)
        {
            var erroresAntes = errores.Count;
            var serie = Limpiar(fila.Serie);
            var editorial = Limpiar(fila.Editorial);
            var edicion = Limpiar(fila.Edicion);

            ValidarObligatorio(serie, fila.Fila, "Serie", "La serie es obligatoria.", Serie.TituloMaximo, "La serie", errores);
            ValidarObligatorio(editorial, fila.Fila, "Editorial", "La editorial es obligatoria.", Serie.EditorialMaxima, "La editorial", errores);

            if (edicion is not null && edicion.Length > FilaEnCuarentena.EdicionMaxima)
            {
                errores.Add(new(
                    fila.Fila,
                    "Edicion",
                    $"La edición no puede superar los {FilaEnCuarentena.EdicionMaxima} caracteres."));
            }

            int? numero = null;
            var textoNumero = Limpiar(fila.Numero);
            if (textoNumero is not null)
            {
                if (!int.TryParse(textoNumero, NumberStyles.None, CultureInfo.InvariantCulture, out var valor) || valor <= 0)
                {
                    errores.Add(new(
                        fila.Fila,
                        "Numero",
                        "El número debe ser un entero positivo o quedar vacío."));
                }
                else
                {
                    numero = valor;
                }
            }

            string? codigo = null;
            var textoCodigo = Limpiar(fila.Codigo);
            if (textoCodigo is not null)
            {
                try
                {
                    codigo = new CodigoEan(textoCodigo).Valor;
                }
                catch (ArgumentException excepcion)
                {
                    errores.Add(new(fila.Fila, "Codigo", excepcion.Message));
                }
            }

            if (errores.Count == erroresAntes && serie is not null && editorial is not null)
            {
                validadas.Add(new FilaConciliacionValidada(
                    fila.Fila,
                    serie,
                    editorial,
                    numero,
                    edicion,
                    codigo));
            }
        }

        return new(validadas, errores);
    }

    private static void ValidarObligatorio(
        string? valor,
        int fila,
        string campo,
        string motivoObligatorio,
        int maximo,
        string etiqueta,
        List<ErrorConciliacion> errores)
    {
        if (valor is null)
        {
            errores.Add(new ErrorConciliacion(fila, campo, motivoObligatorio));
            return;
        }

        if (valor.Length > maximo)
        {
            errores.Add(new ErrorConciliacion(
                fila,
                campo,
                $"{etiqueta} no puede superar los {maximo} caracteres."));
        }
    }

    private static string? Limpiar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
