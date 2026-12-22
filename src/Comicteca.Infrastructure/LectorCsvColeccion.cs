using System.Text;
using Comicteca.Application;

namespace Comicteca.Infrastructure;

/// <summary>Fila cruda del CSV de colección antes de validar el número y el código.</summary>
public sealed record FilaColeccionCsv(
    int Fila,
    string? Serie,
    string? Editorial,
    string? Numero,
    string? Edicion,
    string? Codigo);

/// <summary>Resultado de leer un CSV de colección para conciliar.</summary>
public sealed record LecturaCsvColeccion(
    IReadOnlyList<FilaColeccionCsv> Filas,
    IReadOnlyList<ErrorConciliacion> Errores);

/// <summary>
/// Lee el CSV de la colección con cabecera <c>Serie,Editorial,Numero,Edicion</c> y,
/// opcionalmente, una quinta columna con el EAN/ISBN de la fila: <c>Codigo</c> o sus
/// alias <c>CodigoEan</c> e <c>Isbn</c>. Respeta las comillas dobles y las comas dentro
/// de un título, igual que la carga de la colección.
/// </summary>
public static class LectorCsvColeccion
{
    private const int ColumnasMinimas = 4;

    private const int ColumnasMaximas = 5;

    private static readonly string[] CabeceraBase =
        ["Serie", "Editorial", "Numero", "Edicion"];

    private static readonly string[] NombresCodigo =
        ["Codigo", "CodigoEan", "Isbn"];

    public static LecturaCsvColeccion Leer(string contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);

        var filas = new List<FilaColeccionCsv>();
        var errores = new List<ErrorConciliacion>();

        if (string.IsNullOrWhiteSpace(contenido))
        {
            errores.Add(ErrorCabecera(1));
            return new(filas, errores);
        }

        var lineas = contenido
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

        var indiceCabecera = -1;
        for (var i = 0; i < lineas.Length; i++)
        {
            if (i == 0)
            {
                lineas[0] = lineas[0].TrimStart('\uFEFF');
            }

            if (!string.IsNullOrWhiteSpace(lineas[i]))
            {
                indiceCabecera = i;
                break;
            }
        }

        if (indiceCabecera < 0)
        {
            errores.Add(ErrorCabecera(1));
            return new(filas, errores);
        }

        var cabecera = Separar(lineas[indiceCabecera], out var cabeceraCompleta);
        if (!cabeceraCompleta || !CabeceraValida(cabecera, out var columnas))
        {
            errores.Add(ErrorCabecera(indiceCabecera + 1));
            return new(filas, errores);
        }

        for (var i = indiceCabecera + 1; i < lineas.Length; i++)
        {
            var linea = lineas[i];
            if (string.IsNullOrWhiteSpace(linea))
            {
                continue;
            }

            var campos = Separar(linea, out var completa);
            if (!completa)
            {
                errores.Add(new ErrorConciliacion(i + 1, "Fila", "Hay comillas sin cerrar."));
                continue;
            }

            if (campos.Count != columnas)
            {
                errores.Add(new ErrorConciliacion(
                    i + 1,
                    "Fila",
                    $"Se esperaban {columnas} columnas y hay {campos.Count}."));
                continue;
            }

            filas.Add(new FilaColeccionCsv(
                i + 1,
                VacioANulo(campos[0]),
                VacioANulo(campos[1]),
                VacioANulo(campos[2]),
                VacioANulo(campos[3]),
                columnas == ColumnasMaximas ? VacioANulo(campos[4]) : null));
        }

        if (errores.Count == 0 && filas.Count == 0)
        {
            errores.Add(new ErrorConciliacion(
                indiceCabecera + 1,
                "Fila",
                "El CSV no contiene filas de colección."));
        }

        return new(filas, errores);
    }

    private static string? VacioANulo(string valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor;

    private static bool CabeceraValida(List<string> cabecera, out int columnas)
    {
        columnas = cabecera.Count;
        if (columnas is < ColumnasMinimas or > ColumnasMaximas)
        {
            return false;
        }

        for (var i = 0; i < CabeceraBase.Length; i++)
        {
            if (!string.Equals(cabecera[i].Trim(), CabeceraBase[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (columnas == ColumnasMaximas)
        {
            var quinta = cabecera[ColumnasMaximas - 1].Trim();
            return NombresCodigo.Any(nombre =>
                string.Equals(quinta, nombre, StringComparison.OrdinalIgnoreCase));
        }

        return true;
    }

    private static ErrorConciliacion ErrorCabecera(int fila) =>
        new(
            fila,
            "Cabecera",
            $"La cabecera debe ser: {string.Join(',', CabeceraBase)} o la misma con una columna Codigo (también se aceptan CodigoEan e Isbn).");

    private static List<string> Separar(string linea, out bool completa)
    {
        var campos = new List<string>();
        var actual = new StringBuilder();
        var entreComillas = false;

        for (var i = 0; i < linea.Length; i++)
        {
            var caracter = linea[i];
            if (entreComillas)
            {
                if (caracter == '"')
                {
                    if (i + 1 < linea.Length && linea[i + 1] == '"')
                    {
                        actual.Append('"');
                        i++;
                    }
                    else
                    {
                        entreComillas = false;
                    }
                }
                else
                {
                    actual.Append(caracter);
                }
            }
            else if (caracter == '"' && actual.Length == 0)
            {
                entreComillas = true;
            }
            else if (caracter == ',')
            {
                campos.Add(actual.ToString());
                actual.Clear();
            }
            else
            {
                actual.Append(caracter);
            }
        }

        campos.Add(actual.ToString());
        completa = !entreComillas;
        return campos;
    }
}
