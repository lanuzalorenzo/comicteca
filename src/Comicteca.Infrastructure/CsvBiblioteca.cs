using System.Text;
using Comicteca.Application;

namespace Comicteca.Infrastructure;

/// <summary>Resultado de leer un CSV de fichas de Biblioteca antes de validar sus datos.</summary>
public sealed record LecturaCsvBiblioteca(
    IReadOnlyList<FilaImportacionBiblioteca> Filas,
    IReadOnlyList<ErrorImportacionBiblioteca> Errores);

/// <summary>
/// Lee el CSV de importación de la Biblioteca. La cabecera es fija:
/// <c>Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan</c>. Respeta las comillas
/// dobles y las comas dentro de un título, igual que la carga de la colección.
/// </summary>
public static class LectorCsvBiblioteca
{
    private const int Columnas = 6;

    private static readonly string[] CabeceraEsperada =
        ["Coleccion", "Titulo", "Editorial", "Numero", "Edicion", "CodigoEan"];

    public static LecturaCsvBiblioteca Leer(string contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);

        var filas = new List<FilaImportacionBiblioteca>();
        var errores = new List<ErrorImportacionBiblioteca>();

        if (string.IsNullOrWhiteSpace(contenido))
        {
            errores.Add(new ErrorImportacionBiblioteca(
                1,
                "Cabecera",
                $"La cabecera debe ser: {string.Join(',', CabeceraEsperada)}."));
            return new LecturaCsvBiblioteca(filas, errores);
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
            errores.Add(new ErrorImportacionBiblioteca(
                1,
                "Cabecera",
                $"La cabecera debe ser: {string.Join(',', CabeceraEsperada)}."));
            return new LecturaCsvBiblioteca(filas, errores);
        }

        var cabecera = Separar(lineas[indiceCabecera], out var cabeceraCompleta);
        if (!cabeceraCompleta
            || cabecera.Count != CabeceraEsperada.Length
            || !cabecera.Select((campo, indice) =>
                    string.Equals(campo.Trim(), CabeceraEsperada[indice], StringComparison.OrdinalIgnoreCase))
                .All(igual => igual))
        {
            errores.Add(new ErrorImportacionBiblioteca(
                indiceCabecera + 1,
                "Cabecera",
                $"La cabecera debe ser: {string.Join(',', CabeceraEsperada)}."));
            return new LecturaCsvBiblioteca(filas, errores);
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
                errores.Add(new ErrorImportacionBiblioteca(i + 1, "Fila", "Hay comillas sin cerrar."));
                continue;
            }

            if (campos.Count != Columnas)
            {
                errores.Add(new ErrorImportacionBiblioteca(
                    i + 1,
                    "Fila",
                    $"Se esperaban {Columnas} columnas y hay {campos.Count}."));
                continue;
            }

            filas.Add(new FilaImportacionBiblioteca(
                i + 1,
                campos[0],
                campos[1],
                campos[2],
                campos[3],
                campos[4],
                campos[5]));
        }

        if (errores.Count == 0 && filas.Count == 0)
        {
            errores.Add(new ErrorImportacionBiblioteca(
                indiceCabecera + 1,
                "Fila",
                "El CSV no contiene filas de fichas."));
        }

        return new LecturaCsvBiblioteca(filas, errores);
    }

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
