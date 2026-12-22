using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

/// <summary>
/// La frontera del ADR 0014: una lectura no llena el ChangeTracker y una escritura
/// conserva la entidad seguida hasta que el cambio está persistido.
/// </summary>
public sealed class ConsultaSinSeguimientoTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-seguimiento-{Guid.NewGuid():N}");

    public ConsultaSinSeguimientoTests() => Directory.CreateDirectory(_carpeta);

    [Fact]
    public async Task Una_lectura_no_deja_entidades_en_el_ChangeTracker()
    {
        var ruta = Path.Combine(_carpeta, "lectura.db");
        await using var db = await CrearContextoAsync(ruta);

        var serie = new Serie(Guid.NewGuid(), "Serie Leída", "Editorial X");
        var fichaId = await CrearFichaAsync(db, "Editorial X", 1, "Rústica");
        serie.AgregarTomo(fichaId);
        db.Series.Add(serie);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var lector = new EfSerieReader(db);
        var listado = await lector.ListarAsync(ConsultaDeSeries.Crear());
        var detalle = await lector.ObtenerAsync(serie.Id);

        Assert.Single(listado.Series);
        Assert.NotNull(detalle);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Las_escrituras_dejan_la_entidad_seguida_y_persistida()
    {
        var ruta = Path.Combine(_carpeta, "escritura.db");
        await using var db = await CrearContextoAsync(ruta);

        var escritor = new EfSerieWriter(db);
        var id = await escritor.CrearSerieAsync("Serie Escrita", "Editorial Y");

        Assert.NotNull(id);

        var nueva = Assert.Single(db.ChangeTracker.Entries<Serie>());
        Assert.Equal(id, nueva.Entity.Id);
        Assert.Equal(EntityState.Unchanged, nueva.State);

        // Segunda fase: la serie ya existe y se carga para añadirle un tomo. El
        // Include del escritor deja la serie y el tomo nuevos en el ChangeTracker.
        db.ChangeTracker.Clear();
        var fichaId = await CrearFichaAsync(db, "Editorial Y", 1, "Rústica");
        db.ChangeTracker.Clear();
        var alta = await escritor.AgregarTomoAsync(id.Value, fichaId);

        Assert.Equal(EstadoAltaTomo.Creado, alta.Estado);
        var tomoId = alta.Id;
        Assert.NotNull(tomoId);

        var existente = Assert.Single(db.ChangeTracker.Entries<Serie>());
        Assert.Equal(id, existente.Entity.Id);
        Assert.Equal(EntityState.Unchanged, existente.State);

        var tomo = Assert.Single(db.ChangeTracker.Entries<Tomo>());
        Assert.Equal(tomoId, tomo.Entity.Id);
        Assert.Equal(EntityState.Unchanged, tomo.State);

        await using var comprobacion = new ComictecaDbContext(Opciones(ruta));
        Assert.True(await comprobacion.Series.AsNoTracking().AnyAsync(serie => serie.Id == id));
        Assert.True(await comprobacion.Tomos.AsNoTracking().AnyAsync(tomo => tomo.Id == tomoId));
    }

    private static async Task<Guid> CrearFichaAsync(ComictecaDbContext db, string editorial, int? numero, string? edicion)
    {
        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), $"Colección {Guid.NewGuid():N}");
        var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, $"Obra {Guid.NewGuid():N}");
        var ficha = new FichaBiblioteca(Guid.NewGuid(), obra.Id, editorial, numero, edicion);
        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.Add(ficha);
        await db.SaveChangesAsync();
        return ficha.Id;
    }

    private static async Task<ComictecaDbContext> CrearContextoAsync(string ruta)
    {
        var db = new ComictecaDbContext(Opciones(ruta));
        await db.Database.MigrateAsync();
        return db;
    }

    private static DbContextOptions<ComictecaDbContext> Opciones(string ruta) =>
        new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={ruta}")
            .Options;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_carpeta, recursive: true);
    }
}
