using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

public sealed class AsociacionCuentaTests : IDisposable
{
    private readonly string _carpeta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-asociaciones-{Guid.NewGuid():N}");

    public AsociacionCuentaTests() => Directory.CreateDirectory(_carpeta);

    [Fact]
    public void Permite_leido_sin_tengo_y_guarda_la_cuenta_recortada()
    {
        var fichaId = Guid.NewGuid();
        var asociacion = new AsociacionCuenta(Guid.NewGuid(), "  cuenta-real  ", fichaId, tengo: false, leido: true);

        Assert.Equal("cuenta-real", asociacion.CuentaId);
        Assert.Equal(fichaId, asociacion.FichaBibliotecaId);
        Assert.False(asociacion.Tengo);
        Assert.True(asociacion.Leido);
    }

    [Fact]
    public void Rechaza_identificadores_vacios_cuenta_invalida_y_sin_marcas()
    {
        var fichaId = Guid.NewGuid();
        var cuenta = "cuenta-real";

        Assert.Throws<ArgumentException>(() =>
            new AsociacionCuenta(Guid.Empty, cuenta, fichaId, true, false));
        Assert.Throws<ArgumentException>(() =>
            new AsociacionCuenta(Guid.NewGuid(), "", fichaId, true, false));
        Assert.Throws<ArgumentException>(() =>
            new AsociacionCuenta(Guid.NewGuid(), "   ", fichaId, true, false));
        Assert.Throws<ArgumentException>(() =>
            new AsociacionCuenta(Guid.NewGuid(), new string('c', AsociacionCuenta.CuentaMaxima + 1), fichaId, true, false));
        Assert.Throws<ArgumentException>(() =>
            new AsociacionCuenta(Guid.NewGuid(), cuenta, Guid.Empty, true, false));
        Assert.Throws<ArgumentException>(() =>
            new AsociacionCuenta(Guid.NewGuid(), cuenta, fichaId, false, false));
    }

    [Fact]
    public void Actualizar_rechaza_quitar_las_dos_marcas_sin_alterar_el_estado()
    {
        var asociacion = new AsociacionCuenta(Guid.NewGuid(), "cuenta-real", Guid.NewGuid(), true, true);

        var error = Assert.Throws<ArgumentException>(() => asociacion.Actualizar(false, false));
        Assert.Contains("Tengo", error.Message, StringComparison.Ordinal);
        Assert.True(asociacion.Tengo);
        Assert.True(asociacion.Leido);

        asociacion.Actualizar(false, true);
        Assert.False(asociacion.Tengo);
        Assert.True(asociacion.Leido);

        asociacion.Actualizar(true, false);
        Assert.True(asociacion.Tengo);
        Assert.False(asociacion.Leido);
    }

    [Fact]
    public void Cambiar_cuenta_rechaza_cuenta_vacia_y_recorta_la_nueva()
    {
        var asociacion = new AsociacionCuenta(Guid.NewGuid(), "cuenta-migrada", Guid.NewGuid(), true, false);

        Assert.Throws<ArgumentException>(() => asociacion.CambiarCuenta(" "));
        Assert.Throws<ArgumentException>(() =>
            asociacion.CambiarCuenta(new string('c', AsociacionCuenta.CuentaMaxima + 1)));

        asociacion.CambiarCuenta("  cuenta-real ");
        Assert.Equal("cuenta-real", asociacion.CuentaId);
        Assert.True(asociacion.Tengo);
        Assert.False(asociacion.Leido);
    }

    [Fact]
    public async Task Reclamar_pasa_el_marcador_a_la_cuenta_destino_conservando_estados_y_otras_cuentas()
    {
        var ruta = RutaNueva();
        await using var db = await CrearContextoAsync(ruta);
        var (fichaUno, fichaDos) = await CrearFichasAsync(db);

        db.AsociacionesCuenta.AddRange(
            new AsociacionCuenta(Guid.NewGuid(), AsociacionCuenta.CuentaDeMigracion, fichaUno.Id, true, false),
            new AsociacionCuenta(Guid.NewGuid(), AsociacionCuenta.CuentaDeMigracion, fichaDos.Id, false, true),
            new AsociacionCuenta(Guid.NewGuid(), "cuenta-ajena", fichaUno.Id, true, true));
        await db.SaveChangesAsync();

        var reclamadas = await ReclamacionDeCuenta.ReclamarAsync(db, "  cuenta-real  ");

        Assert.Equal(2, reclamadas);
        var deUno = await db.AsociacionesCuenta.AsNoTracking()
            .SingleAsync(asociacion => asociacion.CuentaId == "cuenta-real" && asociacion.FichaBibliotecaId == fichaUno.Id);
        Assert.True(deUno.Tengo);
        Assert.False(deUno.Leido);
        var deDos = await db.AsociacionesCuenta.AsNoTracking()
            .SingleAsync(asociacion => asociacion.CuentaId == "cuenta-real" && asociacion.FichaBibliotecaId == fichaDos.Id);
        Assert.False(deDos.Tengo);
        Assert.True(deDos.Leido);
        Assert.False(await db.AsociacionesCuenta.AsNoTracking()
            .AnyAsync(asociacion => asociacion.CuentaId == AsociacionCuenta.CuentaDeMigracion));
        var ajena = await db.AsociacionesCuenta.AsNoTracking()
            .SingleAsync(asociacion => asociacion.CuentaId == "cuenta-ajena");
        Assert.Equal(fichaUno.Id, ajena.FichaBibliotecaId);
        Assert.True(ajena.Tengo);
        Assert.True(ajena.Leido);
    }

    [Fact]
    public async Task Reclamar_conserva_la_asociacion_existente_y_retira_el_duplicado_marcador()
    {
        var ruta = RutaNueva();
        await using var db = await CrearContextoAsync(ruta);
        var (fichaUno, fichaDos) = await CrearFichasAsync(db);

        db.AsociacionesCuenta.AddRange(
            new AsociacionCuenta(Guid.NewGuid(), "cuenta-real", fichaUno.Id, false, true),
            new AsociacionCuenta(Guid.NewGuid(), AsociacionCuenta.CuentaDeMigracion, fichaUno.Id, true, false),
            new AsociacionCuenta(Guid.NewGuid(), AsociacionCuenta.CuentaDeMigracion, fichaDos.Id, true, false));
        await db.SaveChangesAsync();

        var reclamadas = await ReclamacionDeCuenta.ReclamarAsync(db, "cuenta-real");

        Assert.Equal(1, reclamadas);
        var deUno = await db.AsociacionesCuenta.AsNoTracking()
            .SingleAsync(asociacion => asociacion.FichaBibliotecaId == fichaUno.Id);
        Assert.Equal("cuenta-real", deUno.CuentaId);
        Assert.False(deUno.Tengo);
        Assert.True(deUno.Leido);
        var deDos = await db.AsociacionesCuenta.AsNoTracking()
            .SingleAsync(asociacion => asociacion.FichaBibliotecaId == fichaDos.Id);
        Assert.Equal("cuenta-real", deDos.CuentaId);
        Assert.True(deDos.Tengo);
        Assert.False(deDos.Leido);
        Assert.False(await db.AsociacionesCuenta.AsNoTracking()
            .AnyAsync(asociacion => asociacion.CuentaId == AsociacionCuenta.CuentaDeMigracion));
    }

    [Fact]
    public async Task Reclamar_sin_pendientes_o_con_destino_marcador_no_cambia_nada()
    {
        var ruta = RutaNueva();
        await using var db = await CrearContextoAsync(ruta);
        var (fichaUno, fichaDos) = await CrearFichasAsync(db);

        db.AsociacionesCuenta.AddRange(
            new AsociacionCuenta(Guid.NewGuid(), "cuenta-real", fichaUno.Id, true, false),
            new AsociacionCuenta(Guid.NewGuid(), AsociacionCuenta.CuentaDeMigracion, fichaDos.Id, true, false));
        await db.SaveChangesAsync();

        Assert.Equal(0, await ReclamacionDeCuenta.ReclamarAsync(db, AsociacionCuenta.CuentaDeMigracion));
        Assert.Equal(0, await ReclamacionDeCuenta.ReclamarAsync(db, " "));

        var deDos = await db.AsociacionesCuenta.AsNoTracking()
            .SingleAsync(asociacion => asociacion.FichaBibliotecaId == fichaDos.Id);
        Assert.Equal(AsociacionCuenta.CuentaDeMigracion, deDos.CuentaId);
        Assert.True(await db.AsociacionesCuenta.AsNoTracking()
            .AnyAsync(asociacion => asociacion.CuentaId == "cuenta-real"
                && asociacion.FichaBibliotecaId == fichaUno.Id));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_carpeta, recursive: true);
    }

    private string RutaNueva() => Path.Combine(_carpeta, $"{Guid.NewGuid():N}.db");

    private static async Task<ComictecaDbContext> CrearContextoAsync(string ruta)
    {
        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={ruta}")
            .Options;
        var db = new ComictecaDbContext(opciones);
        await db.Database.MigrateAsync();
        return db;
    }

    private static async Task<(FichaBiblioteca FichaUno, FichaBiblioteca FichaDos)> CrearFichasAsync(
        ComictecaDbContext db)
    {
        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), $"Colección {Guid.NewGuid():N}");
        var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, $"Obra {Guid.NewGuid():N}");
        var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial Z", 1, null);
        var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial Z", 2, null);
        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
        await db.SaveChangesAsync();
        return (fichaUno, fichaDos);
    }
}
