using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

/// <summary>
/// Casos de uso de alta y baja de tomos a través de la interfaz de Application
/// con una base SQLite temporal: la ficha se referencia, no se copia ni se borra.
/// </summary>
public sealed class AltaTomoApplicationTests : IDisposable
{
    private readonly string _ruta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-alta-tomo-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Agregar_tomo_sin_ficha_valida_lanza_argumento()
    {
        await using var db = await CrearContextoAsync();
        var serie = await CrearSerieAsync(db, "Serie Sin Ficha");
        var escritor = new EfSerieWriter(db);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            escritor.AgregarTomoAsync(serie.Id, Guid.Empty));
    }

    [Fact]
    public async Task Agregar_tomo_con_ficha_o_serie_inexistente_devuelve_no_encontrado()
    {
        await using var db = await CrearContextoAsync();
        var escritor = new EfSerieWriter(db);
        var ficha = await CrearFichaAsync(db, "Editorial Z", 1, "Rústica", "9780306406157");
        var serie = await CrearSerieAsync(db, "Serie Con Ficha");

        var sinSerie = await escritor.AgregarTomoAsync(Guid.NewGuid(), ficha.Id);
        var sinFicha = await escritor.AgregarTomoAsync(serie.Id, Guid.NewGuid());

        Assert.Equal(EstadoAltaTomo.NoEncontrado, sinSerie.Estado);
        Assert.Equal(EstadoAltaTomo.NoEncontrado, sinFicha.Estado);
        Assert.Equal(0, await db.Tomos.CountAsync());
    }

    [Fact]
    public async Task Agregar_tomo_enlaza_la_ficha_y_deriva_codigo_y_catalogo()
    {
        await using var db = await CrearContextoAsync();
        var serie = await CrearSerieAsync(db, "Serie Enlazada");
        var ficha = await CrearFichaAsync(db, "Editorial de la Ficha", 4, "Cartoné", "9780306406157");
        var fichasAntes = await db.FichasBiblioteca.AsNoTracking().CountAsync();
        var fichaAntes = await db.FichasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == ficha.Id);
        var escritor = new EfSerieWriter(db);

        var alta = await escritor.AgregarTomoAsync(serie.Id, ficha.Id);

        Assert.Equal(EstadoAltaTomo.Creado, alta.Estado);
        Assert.Equal(fichasAntes, await db.FichasBiblioteca.AsNoTracking().CountAsync());
        var fichaDespues = await db.FichasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == ficha.Id);
        Assert.Equal(fichaAntes.Id, fichaDespues.Id);
        Assert.Equal(fichaAntes.ObraId, fichaDespues.ObraId);
        Assert.Equal(fichaAntes.Editorial, fichaDespues.Editorial);
        Assert.Equal(fichaAntes.Numero, fichaDespues.Numero);
        Assert.Equal(fichaAntes.Edicion, fichaDespues.Edicion);
        Assert.Equal(fichaAntes.CodigoEan, fichaDespues.CodigoEan);
        Assert.NotNull(alta.Id);
        var tomo = await db.Tomos.AsNoTracking().SingleAsync(otro => otro.Id == alta.Id);
        Assert.Equal(ficha.Id, tomo.FichaBibliotecaId);
        Assert.Equal(new CodigoEan("9780306406157"), tomo.Codigo);
        Assert.Null(tomo.NumeroHeredado);
        Assert.Null(tomo.EdicionHeredada);

        var lector = new EfSerieReader(db);
        var detalle = await lector.ObtenerAsync(serie.Id);
        Assert.NotNull(detalle);
        var leido = Assert.Single(detalle.Tomos);
        Assert.Equal(alta.Id, leido.Id);
        Assert.Equal(ficha.Id, leido.FichaBibliotecaId);
        Assert.Equal("Obra de prueba", leido.Titulo);
        Assert.Equal("Editorial de la Ficha", leido.Editorial);
        Assert.Equal(4, leido.Numero);
        Assert.Equal("Cartoné", leido.Edicion);
        Assert.Equal("9780306406157", leido.CodigoEan);
    }

    [Fact]
    public async Task Segunda_referencia_a_la_misma_ficha_devuelve_ficha_duplicada()
    {
        await using var db = await CrearContextoAsync();
        var primera = await CrearSerieAsync(db, "Serie Primera");
        var segunda = await CrearSerieAsync(db, "Serie Segunda");
        var ficha = await CrearFichaAsync(db, "Editorial Z", 1, "Rústica", null);
        var escritor = new EfSerieWriter(db);

        var creada = await escritor.AgregarTomoAsync(primera.Id, ficha.Id);
        var repetida = await escritor.AgregarTomoAsync(segunda.Id, ficha.Id);

        Assert.Equal(EstadoAltaTomo.Creado, creada.Estado);
        Assert.Equal(EstadoAltaTomo.FichaDuplicada, repetida.Estado);
        Assert.Equal(1, await db.Tomos.CountAsync());
    }

    [Fact]
    public async Task Codigo_ean_duplicado_en_otro_tomo_devuelve_codigo_duplicado()
    {
        await using var db = await CrearContextoAsync();
        var serie = await CrearSerieAsync(db, "Serie Código Duplicado");
        var ficha = await CrearFichaAsync(db, "Editorial Z", 1, "Rústica", "9780306406157");

        var tomoHeredado = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({tomoHeredado}, {serie.Id}, NULL, NULL, NULL, {"9780306406157"});
            """);

        var escritor = new EfSerieWriter(db);
        var alta = await escritor.AgregarTomoAsync(serie.Id, ficha.Id);

        Assert.Equal(EstadoAltaTomo.CodigoDuplicado, alta.Estado);
        Assert.Equal(1, await db.Tomos.CountAsync());
        Assert.True(await db.FichasBiblioteca.AsNoTracking().AnyAsync(otra => otra.Id == ficha.Id));
    }

    [Fact]
    public async Task Borrar_tomo_solo_quita_la_posesion_y_conserva_la_ficha()
    {
        await using var db = await CrearContextoAsync();
        var serie = await CrearSerieAsync(db, "Serie Baja");
        var ficha = await CrearFichaAsync(db, "Editorial Z", 2, "Deluxe", "9780306406157");
        var escritor = new EfSerieWriter(db);
        var alta = await escritor.AgregarTomoAsync(serie.Id, ficha.Id);
        Assert.Equal(EstadoAltaTomo.Creado, alta.Estado);

        var borrado = await escritor.BorrarTomoAsync(serie.Id, alta.Id!.Value);

        Assert.True(borrado);
        Assert.False(await db.Tomos.AsNoTracking().AnyAsync(tomo => tomo.Id == alta.Id));
        var fichaConservada = await db.FichasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == ficha.Id);
        Assert.Equal(ficha.Id, fichaConservada.Id);
        Assert.Equal(new CodigoEan("9780306406157"), fichaConservada.CodigoEan);
        var fichaLeida = await new EfBibliotecaReader(db).ObtenerAsync(ficha.Id);
        Assert.NotNull(fichaLeida);
        Assert.Equal("Editorial Z", fichaLeida.Editorial);
        Assert.False(await escritor.BorrarTomoAsync(serie.Id, alta.Id.Value));
    }

    [Fact]
    public async Task Borrar_serie_no_borra_la_ficha_de_biblioteca()
    {
        await using var db = await CrearContextoAsync();
        var serie = await CrearSerieAsync(db, "Serie Baja Completa");
        var ficha = await CrearFichaAsync(db, "Editorial Z", 1, null, null);
        var escritor = new EfSerieWriter(db);
        var alta = await escritor.AgregarTomoAsync(serie.Id, ficha.Id);
        Assert.Equal(EstadoAltaTomo.Creado, alta.Estado);

        Assert.True(await escritor.BorrarSerieAsync(serie.Id));

        Assert.False(await db.Series.AsNoTracking().AnyAsync(otra => otra.Id == serie.Id));
        Assert.False(await db.Tomos.AsNoTracking().AnyAsync(tomo => tomo.SerieId == serie.Id));
        Assert.True(await db.FichasBiblioteca.AsNoTracking().AnyAsync(otra => otra.Id == ficha.Id));
    }

    private async Task<ComictecaDbContext> CrearContextoAsync()
    {
        var db = new ComictecaDbContext(Opciones());
        await db.Database.MigrateAsync();
        return db;
    }

    private DbContextOptions<ComictecaDbContext> Opciones() =>
        new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_ruta}")
            .Options;

    private static async Task<Serie> CrearSerieAsync(ComictecaDbContext db, string titulo)
    {
        var serie = new Serie(Guid.NewGuid(), titulo, "Editorial Z");
        db.Series.Add(serie);
        await db.SaveChangesAsync();
        return serie;
    }

    private static async Task<FichaBiblioteca> CrearFichaAsync(
        ComictecaDbContext db,
        string editorial,
        int? numero,
        string? edicion,
        string? codigoEan)
    {
        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), $"Colección {Guid.NewGuid():N}");
        var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra de prueba");
        var ficha = new FichaBiblioteca(
            Guid.NewGuid(),
            obra.Id,
            editorial,
            numero,
            edicion,
            codigoEan is null ? null : new CodigoEan(codigoEan));
        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.Add(ficha);
        await db.SaveChangesAsync();
        return ficha;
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
