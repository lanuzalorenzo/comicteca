using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

public sealed class FiltroUnicodeTests : IDisposable
{
    private readonly string _ruta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-unicode-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task El_filtro_pliega_mayusculas_y_minusculas_en_sqlite_con_tildes()
    {
        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_ruta}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);
        await db.Database.MigrateAsync();

        db.Series.Add(new Serie(Guid.NewGuid(), "Óxido", "Cómic Nova"));
        await db.SaveChangesAsync();

        var lector = new EfSerieReader(db);
        var porMinuscula = await lector.ListarAsync(ConsultaDeSeries.Crear(texto: "óxido"));
        Assert.Equal("Óxido", Assert.Single(porMinuscula.Series).Titulo);

        var porMayuscula = await lector.ListarAsync(ConsultaDeSeries.Crear(texto: "ÓXIDO"));
        Assert.Single(porMayuscula.Series);

        var porEditorial = await lector.ListarAsync(ConsultaDeSeries.Crear(editorial: "cómic nova"));
        Assert.Equal("Óxido", Assert.Single(porEditorial.Series).Titulo);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_ruta))
        {
            File.Delete(_ruta);
        }
    }
}
