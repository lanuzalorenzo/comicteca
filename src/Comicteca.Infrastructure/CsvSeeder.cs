using System.Text;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Carga inicial del catálogo de demostración desde el CSV exportado. Solo escribe si
/// no existe ninguna ficha de Biblioteca ni quedan series o tomos heredados y, cuando
/// hay cuenta de demostración, deja sus asociaciones con «Tengo» marcado y «Leído» sin marcar.
/// </summary>
public static class CsvSeeder
{
    public static async Task SembrarAsync(
        ComictecaDbContext db,
        string ruta,
        string? cuentaDemo = null,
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
        var grupos = new Dictionary<(string Titulo, string Editorial), List<(int? Numero, string? Edicion)>>();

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
            tomos.Add((numero, edicion));
        }

        var biblioteca = new Biblioteca();
        var coleccion = biblioteca.AgregarColeccion(Guid.NewGuid(), "Colección de demostración");
        var obras = new Dictionary<string, ObraBiblioteca>(StringComparer.Ordinal);

        foreach (var ((titulo, editorial), tomos) in grupos)
        {
            if (!obras.TryGetValue(titulo, out var obra))
            {
                obra = biblioteca.AgregarObra(Guid.NewGuid(), coleccion.Id, titulo);
                obras[obra.Titulo] = obra;
            }

            foreach (var (numero, edicion) in tomos)
            {
                biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, editorial, numero, edicion);
            }
        }

        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.AddRange(obras.Values);
        db.FichasBiblioteca.AddRange(biblioteca.Fichas);

        if (!string.IsNullOrWhiteSpace(cuentaDemo))
        {
            db.AsociacionesCuenta.AddRange(biblioteca.Fichas.Select(ficha =>
                new AsociacionCuenta(Guid.NewGuid(), cuentaDemo, ficha.Id, tengo: true, leido: false)));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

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
