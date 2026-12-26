using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

public sealed class CsvSeederTests : IDisposable
{
    private const string CuentaDemo = "cuenta-demo";
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), $"comicteca-seeder-{Guid.NewGuid():N}");
    private readonly string _csv;

    public CsvSeederTests()
    {
        Directory.CreateDirectory(_carpeta);
        _csv = Path.Combine(_carpeta, "coleccion.csv");
        File.WriteAllText(
            _csv,
            "Serie,Editorial,Numero,Edicion\n" +
            "Demo,Uno,1,Rústica\n");
    }

    [Fact]
    public async Task Siembra_el_catalogo_y_las_asociaciones_de_demostracion_si_la_base_esta_vacia()
    {
        await using var db = await CrearBaseAsync("vacia");

        await CsvSeeder.SembrarAsync(db, _csv, CuentaDemo);

        Assert.Equal(1, await db.FichasBiblioteca.CountAsync());
        Assert.Equal(1, await db.AsociacionesCuenta.CountAsync());
        var asociacion = await db.AsociacionesCuenta.SingleAsync();
        Assert.Equal(CuentaDemo, asociacion.CuentaId);
        Assert.True(asociacion.Tengo);
        Assert.False(asociacion.Leido);
    }

    [Fact]
    public async Task No_siembra_demostracion_si_quedan_series_heredadas()
    {
        await using var db = await CrearBaseAsync("heredada");
        db.Series.Add(new Serie(Guid.NewGuid(), "Serie heredada", "Editorial heredada"));
        await db.SaveChangesAsync();

        await CsvSeeder.SembrarAsync(db, _csv, CuentaDemo);

        Assert.Equal(0, await db.FichasBiblioteca.CountAsync());
        Assert.Equal(0, await db.AsociacionesCuenta.CountAsync());
        Assert.Equal(1, await db.Series.CountAsync());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_carpeta, recursive: true);
    }

    private async Task<ComictecaDbContext> CrearBaseAsync(string nombre)
    {
        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_carpeta, $"{nombre}.db")}")
            .Options;
        var db = new ComictecaDbContext(opciones);
        await db.Database.MigrateAsync();
        return db;
    }
}
