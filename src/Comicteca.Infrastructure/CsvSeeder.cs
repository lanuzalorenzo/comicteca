using System.Text;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Carga inicial de la colección desde el CSV exportado. Solo escribe si no existe
/// ninguna ficha de Biblioteca ni quedan series o tomos heredados. La cuenta local
/// recibe una asociación por ficha con «Tengo» marcado; «Leído» sale de la quinta
/// columna opcional (<c>si</c>/<c>true</c>/<c>1</c>) y por defecto es falso.
/// </summary>
public static class CsvSeeder
{
    public static async Task SembrarAsync(
        ComictecaDbContext db,
        string ruta,
        string? cuentaDemo = null,
        string nombreColeccion = "Colección de demostración",
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(ruta))
        {
            throw new FileNotFoundException("No se encontró el CSV de la colección.", ruta);
        }

        if (await db.FichasBiblioteca.AsNoTracking().AnyAsync(cancellationToken)
            || await db.Series.AsNoTracking().AnyAsync(cancellationToken)
            || await db.Tomos.AsNoTracking().AnyAsync(cancellationToken))
        {
            return;
        }

        var lineas = await File.ReadAllLinesAsync(ruta, cancellationToken);
        var grupos = new Dictionary<(string Titulo, string Editorial), List<(int? Numero, string? Edicion, bool Leido)>>();

        foreach (var linea in lineas.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(linea))
            {
                continue;
            }

            var campos = Separar(linea);
            if (campos.Count < 2)
            {
                continue;
            }

            var clave = (campos[0].Trim(), campos[1].Trim());
            if (!grupos.TryGetValue(clave, out var tomos))
            {
                grupos[clave] = tomos = [];
            }

            var numero = campos.Count > 2 && int.TryParse(campos[2], out var valor) ? valor : (int?)null;
            var edicion = campos.Count > 3 && !string.IsNullOrWhiteSpace(campos[3]) ? campos[3].Trim() : null;
            var leido = campos.Count > 4 && EsVerdadero(campos[4]);
            tomos.Add((numero, edicion, leido));
        }

        var biblioteca = new Biblioteca();
        var coleccion = biblioteca.AgregarColeccion(Guid.NewGuid(), nombreColeccion);
        var obras = new Dictionary<string, ObraBiblioteca>(StringComparer.Ordinal);
        var leidos = new Dictionary<Guid, bool>();

        foreach (var ((titulo, editorial), tomos) in grupos)
        {
            if (!obras.TryGetValue(titulo, out var obra))
            {
                obra = biblioteca.AgregarObra(Guid.NewGuid(), coleccion.Id, titulo);
                obras[obra.Titulo] = obra;
            }

            foreach (var (numero, edicion, leido) in tomos)
            {
                var ficha = biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, editorial, numero, edicion);
                leidos[ficha.Id] = leido;
            }
        }

        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.AddRange(obras.Values);
        db.FichasBiblioteca.AddRange(biblioteca.Fichas);

        if (!string.IsNullOrWhiteSpace(cuentaDemo))
        {
            db.AsociacionesCuenta.AddRange(biblioteca.Fichas.Select(ficha =>
                new AsociacionCuenta(Guid.NewGuid(), cuentaDemo, ficha.Id, tengo: true, leido: leidos[ficha.Id])));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool EsVerdadero(string valor) =>
        valor.Trim().ToLowerInvariant() is "si" or "sí" or "true" or "1" or "verdadero" or "x";

    /// <summary>Separa una línea de CSV respetando las comillas dobles.</summary>
    private static List<string> Separar(string linea)
    {
        var campos = new List<string>();
        var actual = new StringBuilder();
        var entreComillas = false;

        for (var i = 0; i < linea.Length; i++)
        {
            var caracter = linea[i];
            if (caracter == '"')
            {
                if (entreComillas && i + 1 < linea.Length && linea[i + 1] == '"')
                {
                    actual.Append('"');
                    i++;
                }
                else
                {
                    entreComillas = !entreComillas;
                }
            }
            else if (caracter == ',' && !entreComillas)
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
        return campos;
    }
}
