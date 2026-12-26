using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

/// <summary>
/// El viaje completo de la copia: se toma con la API de respaldo de SQLite, se restaura en un
/// archivo nuevo y se lee con el mismo <see cref="ComictecaDbContext"/>. Prueba el archivo, no
/// que la copia se tome a diario: eso es del script.
/// </summary>
public sealed class CopiaSqliteTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), $"comicteca-copia-{Guid.NewGuid():N}");

    public CopiaSqliteTests() => Directory.CreateDirectory(_carpeta);

    [Fact]
    public async Task Una_copia_restaurada_tiene_las_mismas_fichas_y_asociaciones()
    {
        var origen = Path.Combine(_carpeta, "origen.db");
        var copia = Path.Combine(_carpeta, "copia.db");

        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={origen}")
            .Options;

        var fichaDosId = Guid.Empty;
        await using (var db = new ComictecaDbContext(opciones))
        {
            await db.Database.MigrateAsync();

            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Copiada");
            var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Copiada");
            var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial Z", 1, "Rústica");
            var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial Z", 2, null);
            fichaDosId = fichaDos.Id;
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.Add(obra);
            db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
            db.AsociacionesCuenta.AddRange(
                new AsociacionCuenta(Guid.NewGuid(), "cuenta-copia", fichaUno.Id, tengo: true, leido: false),
                new AsociacionCuenta(Guid.NewGuid(), "cuenta-copia", fichaDos.Id, tengo: false, leido: true));

            await db.SaveChangesAsync();
        }

        using (var desde = new SqliteConnection($"Data Source={origen}"))
        using (var hacia = new SqliteConnection($"Data Source={copia}"))
        {
            desde.Open();
            hacia.Open();
            desde.BackupDatabase(hacia);
        }

        Assert.Equal("ok", Integridad(copia));

        var opcionesRestaurada = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={copia}")
            .Options;

        await using var restaurada = new ComictecaDbContext(opcionesRestaurada);

        Assert.Equal("Obra Copiada", (await restaurada.ObrasBiblioteca.SingleAsync()).Titulo);
        Assert.Equal(2, await restaurada.FichasBiblioteca.CountAsync());
        Assert.Equal(2, await restaurada.AsociacionesCuenta.CountAsync());
        var asociacionLeida = await restaurada.AsociacionesCuenta.SingleAsync(
            asociacion => asociacion.FichaBibliotecaId == fichaDosId);
        Assert.False(asociacionLeida.Tengo);
        Assert.True(asociacionLeida.Leido);
    }

    private static string Integridad(string ruta)
    {
        using var conexion = new SqliteConnection($"Data Source={ruta};Mode=ReadOnly");
        conexion.Open();

        using var orden = conexion.CreateCommand();
        orden.CommandText = "PRAGMA integrity_check";

        return (string)orden.ExecuteScalar()!;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_carpeta, recursive: true);
    }
}
