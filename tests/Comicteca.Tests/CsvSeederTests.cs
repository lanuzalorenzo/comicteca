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
            "Serie,Editorial,Numero,Edicion,Leido\n" +
            "Demo,Uno,1,Rústica,si\n" +
            "Demo,Uno,2,Rústica,no\n");
    }

    [Fact]
    public async Task Siembra_el_catalogo_y_las_asociaciones_de_demostracion_si_la_base_esta_vacia()
    {
        await using var db = await CrearBaseAsync("vacia");

        await CsvSeeder.SembrarAsync(db, _csv, CuentaDemo);

        Assert.Equal(2, await db.FichasBiblioteca.CountAsync());
        Assert.Equal(2, await db.AsociacionesCuenta.CountAsync());
        var asociaciones = await db.AsociacionesCuenta.OrderBy(a => a.FichaBibliotecaId).ToListAsync();
        Assert.All(asociaciones, asociacion =>
        {
            Assert.Equal(CuentaDemo, asociacion.CuentaId);
            Assert.True(asociacion.Tengo);
        });
        var fichas = await db.FichasBiblioteca.OrderBy(f => f.Numero).ToListAsync();
        var porFicha = asociaciones.ToDictionary(a => a.FichaBibliotecaId, a => a.Leido);
        Assert.True(porFicha[fichas[0].Id]);
        Assert.False(porFicha[fichas[1].Id]);
        Assert.Equal("Colección de demostración", (await db.ColeccionesBiblioteca.SingleAsync()).Nombre);
    }

    [Fact]
    public async Task El_nombre_de_la_coleccion_y_lo_leido_salen_del_csv()
    {
        await using var db = await CrearBaseAsync("nombre");

        await CsvSeeder.SembrarAsync(db, _csv, CuentaDemo, "Mi colección");

        Assert.Equal("Mi colección", (await db.ColeccionesBiblioteca.SingleAsync()).Nombre);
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
