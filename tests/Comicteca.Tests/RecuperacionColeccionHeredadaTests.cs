using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

/// <summary>
/// Pruebas de la recuperación de Tomos heredados sin ficha: creación de la
/// Biblioteca, enlace, asociación con la cuenta marcador, reutilización de fichas,
/// duplicados, idempotencia y no resurrección de asociaciones borradas.
/// </summary>
public sealed class RecuperacionColeccionHeredadaTests : IDisposable
{
    private const string EanUno = "9780306406157";
    private const string EanDos = "4006381333931";
    private const string CuentaReal = "cuenta-real";

    private readonly string _carpeta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-recuperacion-{Guid.NewGuid():N}");

    public RecuperacionColeccionHeredadaTests() => Directory.CreateDirectory(_carpeta);

    [Fact]
    public async Task Recupera_tomos_heredados_en_fichas_y_asociaciones_que_ve_mi_coleccion()
    {
        var ruta = RutaNueva();
        Guid tomoA1;
        Guid tomoA2;
        Guid tomoB;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var serieA = new Serie(Guid.NewGuid(), "Serie A", "Editorial X");
            var serieB = new Serie(Guid.NewGuid(), "Serie B", "Editorial Y");
            db.Series.AddRange(serieA, serieB);
            await db.SaveChangesAsync();

            tomoA1 = await SembrarHeredadoAsync(db, serieA.Id, 1, "Rústica", null);
            tomoA2 = await SembrarHeredadoAsync(db, serieA.Id, 2, "Cartoné", EanUno);
            tomoB = await SembrarHeredadoAsync(db, serieB.Id, null, null, null);

            var recuperados = await RecuperacionDeColeccionHeredada.RecuperarAsync(db);
            Assert.Equal(3, recuperados);

            var reclamadas = await ReclamacionDeCuenta.ReclamarAsync(db, CuentaReal);
            Assert.Equal(3, reclamadas);
        }

        await using (var db = await AbrirContextoAsync(ruta))
        {
            var coleccion = await db.ColeccionesBiblioteca.AsNoTracking().SingleAsync();
            Assert.Equal(RecuperacionDeColeccionHeredada.NombreColeccion, coleccion.Nombre);
            Assert.Equal(2, await db.ObrasBiblioteca.AsNoTracking().CountAsync());

            var fichas = await db.FichasBiblioteca.AsNoTracking().ToListAsync();
            Assert.Equal(3, fichas.Count);
            var fichaEan = Assert.Single(fichas, ficha => ficha.CodigoEan?.Valor == EanUno);
            Assert.Equal("Editorial X", fichaEan.Editorial);
            Assert.Equal(2, fichaEan.Numero);
            Assert.Equal("Cartoné", fichaEan.Edicion);
            Assert.Contains(fichas, ficha => ficha.Editorial == "Editorial Y" && ficha.Numero is null && ficha.Edicion is null);

            var tomos = await db.Tomos.AsNoTracking().ToListAsync();
            Assert.Equal(3, tomos.Count);
            Assert.All(tomos, tomo =>
            {
                Assert.NotNull(tomo.FichaBibliotecaId);
                Assert.Null(tomo.NumeroHeredado);
                Assert.Null(tomo.EdicionHeredada);
            });
            var fichaA1Id = tomos.Single(tomo => tomo.Id == tomoA1).FichaBibliotecaId;
            var fichaBId = tomos.Single(tomo => tomo.Id == tomoB).FichaBibliotecaId;
            Assert.NotNull(fichaA1Id);
            Assert.NotNull(fichaBId);
            Assert.NotEqual(fichaA1Id, fichaBId);
            Assert.Equal(fichaEan.Id, tomos.Single(tomo => tomo.Id == tomoA2).FichaBibliotecaId);

            var asociaciones = await db.AsociacionesCuenta.AsNoTracking().ToListAsync();
            Assert.Equal(3, asociaciones.Count);
            Assert.All(asociaciones, asociacion =>
            {
                Assert.Equal(CuentaReal, asociacion.CuentaId);
                Assert.True(asociacion.Tengo);
                Assert.False(asociacion.Leido);
            });

            var miColeccion = await new EfMiColeccionReader(db).ListarAsync(
                CuentaReal,
                ConsultaMiColeccion.Crear());
            Assert.Equal(2, miColeccion.Total);
            Assert.Equal(3, miColeccion.TotalTengo);
            Assert.Equal(0, miColeccion.TotalLeido);
        }
    }

    [Fact]
    public async Task Repetir_la_recuperacion_no_duplica_y_no_resucita_una_asociacion_borrada()
    {
        var ruta = RutaNueva();
        Guid fichaId;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var serie = new Serie(Guid.NewGuid(), "Serie Idempotente", "Editorial Z");
            db.Series.Add(serie);
            await db.SaveChangesAsync();
            await SembrarHeredadoAsync(db, serie.Id, 1, null, null);

            Assert.Equal(1, await RecuperacionDeColeccionHeredada.RecuperarAsync(db));
            Assert.Equal(1, await ReclamacionDeCuenta.ReclamarAsync(db, CuentaReal));
            fichaId = await db.FichasBiblioteca.AsNoTracking().Select(ficha => ficha.Id).SingleAsync();

            Assert.Equal(0, await RecuperacionDeColeccionHeredada.RecuperarAsync(db));
            Assert.Equal(0, await ReclamacionDeCuenta.ReclamarAsync(db, CuentaReal));

            var asociacion = await db.AsociacionesCuenta.SingleAsync();
            db.AsociacionesCuenta.Remove(asociacion);
            await db.SaveChangesAsync();
        }

        await using (var comprobacion = await AbrirContextoAsync(ruta))
        {
            Assert.Equal(0, await RecuperacionDeColeccionHeredada.RecuperarAsync(comprobacion));
            Assert.Equal(0, await ReclamacionDeCuenta.ReclamarAsync(comprobacion, CuentaReal));
            Assert.Equal(1, await comprobacion.FichasBiblioteca.CountAsync());
            Assert.Equal(1, await comprobacion.Tomos.CountAsync());
            Assert.Equal(0, await comprobacion.AsociacionesCuenta.CountAsync());
            Assert.Equal(fichaId, await comprobacion.Tomos.Select(tomo => tomo.FichaBibliotecaId).SingleAsync());
        }
    }

    [Fact]
    public async Task Reutiliza_fichas_existentes_por_codigo_y_por_clave_natural_sin_crear_asociacion_si_ya_la_tienen()
    {
        var ruta = RutaNueva();
        Guid fichaCodigoId;
        Guid fichaNaturalId;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección previa");
            var obraCodigo = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra existente por código");
            var obraNatural = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra natural");
            var fichaCodigo = new FichaBiblioteca(
                Guid.NewGuid(),
                obraCodigo.Id,
                "Editorial Código",
                5,
                "Cartoné",
                new CodigoEan(EanUno));
            var fichaNatural = new FichaBiblioteca(
                Guid.NewGuid(),
                obraNatural.Id,
                "Editorial Natural",
                2,
                "Rústica");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.AddRange(obraCodigo, obraNatural);
            db.FichasBiblioteca.AddRange(fichaCodigo, fichaNatural);
            db.AsociacionesCuenta.Add(new AsociacionCuenta(
                Guid.NewGuid(),
                CuentaReal,
                fichaCodigo.Id,
                tengo: false,
                leido: true));
            await db.SaveChangesAsync();
            fichaCodigoId = fichaCodigo.Id;
            fichaNaturalId = fichaNatural.Id;

            var serieCodigo = new Serie(Guid.NewGuid(), "Serie con otro título", "Editorial Otra");
            db.Series.Add(serieCodigo);
            await db.SaveChangesAsync();
            await SembrarHeredadoAsync(db, serieCodigo.Id, 99, "Edición heredada", EanUno);

            // La serie heredada se inserta con espacios y minúsculas para comprobar la normalización.
            var serieNaturalId = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Series" ("Id", "Titulo", "Editorial")
                VALUES ({serieNaturalId}, {" obra NATURAL "}, {" editorial natural "});
                """);
            await SembrarHeredadoAsync(db, serieNaturalId, 2, " rústica ", null);

            var recuperados = await RecuperacionDeColeccionHeredada.RecuperarAsync(db);
            Assert.Equal(2, recuperados);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(2, await comprobacion.FichasBiblioteca.CountAsync());
        Assert.Equal(2, await comprobacion.Tomos.CountAsync());
        Assert.All(
            await comprobacion.Tomos.AsNoTracking().ToListAsync(),
            tomo => Assert.NotNull(tomo.FichaBibliotecaId));

        var fichasEnlazadas = await comprobacion.Tomos.AsNoTracking()
            .Select(tomo => tomo.FichaBibliotecaId!.Value)
            .ToListAsync();
        Assert.Contains(fichaCodigoId, fichasEnlazadas);
        Assert.Contains(fichaNaturalId, fichasEnlazadas);

        // La ficha que ya tenía asociación conserva la suya y no recibe la marcador.
        var deCodigo = await comprobacion.AsociacionesCuenta.AsNoTracking()
            .Where(asociacion => asociacion.FichaBibliotecaId == fichaCodigoId)
            .ToListAsync();
        var asociacionCodigo = Assert.Single(deCodigo);
        Assert.Equal(CuentaReal, asociacionCodigo.CuentaId);
        Assert.False(asociacionCodigo.Tengo);
        Assert.True(asociacionCodigo.Leido);

        // La ficha natural sin asociación recibe la marcador con Tengo y sin Leído.
        var deNatural = Assert.Single(
            await comprobacion.AsociacionesCuenta.AsNoTracking()
                .Where(asociacion => asociacion.FichaBibliotecaId == fichaNaturalId)
                .ToListAsync());
        Assert.Equal(AsociacionCuenta.CuentaDeMigracion, deNatural.CuentaId);
        Assert.True(deNatural.Tengo);
        Assert.False(deNatural.Leido);

        var fichaNaturalLeida = await comprobacion.FichasBiblioteca.AsNoTracking()
            .SingleAsync(ficha => ficha.Id == fichaNaturalId);
        Assert.Equal("Editorial Natural", fichaNaturalLeida.Editorial);
        Assert.Equal(2, fichaNaturalLeida.Numero);
        Assert.Equal("Rústica", fichaNaturalLeida.Edicion);
    }

    [Fact]
    public async Task Dos_tomos_heredados_que_resuelven_a_la_misma_ficha_dejan_un_solo_enlace()
    {
        var ruta = RutaNueva();
        Guid tomoCodigo;
        Guid tomoNaturalUno;
        Guid tomoNaturalDos;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var serieCodigo = new Serie(Guid.NewGuid(), "Serie Código", "Editorial Código");
            var serieNatural = new Serie(Guid.NewGuid(), "Serie Natural", "Editorial Natural");
            db.Series.AddRange(serieCodigo, serieNatural);
            await db.SaveChangesAsync();

            tomoCodigo = await SembrarHeredadoAsync(db, serieCodigo.Id, 1, null, EanDos);
            tomoNaturalUno = await SembrarHeredadoAsync(db, serieNatural.Id, 1, "Rústica", null);
            tomoNaturalDos = await SembrarHeredadoAsync(db, serieNatural.Id, 1, "Rústica", null);

            var recuperados = await RecuperacionDeColeccionHeredada.RecuperarAsync(db);
            Assert.Equal(2, recuperados);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(2, await comprobacion.FichasBiblioteca.CountAsync());
        Assert.Equal(2, await comprobacion.Tomos.CountAsync());
        Assert.Equal(2, await comprobacion.AsociacionesCuenta.CountAsync());
        Assert.All(
            await comprobacion.AsociacionesCuenta.AsNoTracking().ToListAsync(),
            asociacion =>
            {
                Assert.Equal(AsociacionCuenta.CuentaDeMigracion, asociacion.CuentaId);
                Assert.True(asociacion.Tengo);
                Assert.False(asociacion.Leido);
            });

        var idsEnlazados = await comprobacion.Tomos.AsNoTracking()
            .Select(tomo => tomo.Id)
            .ToListAsync();
        Assert.Equal(2, idsEnlazados.Count);
        Assert.Contains(tomoCodigo, idsEnlazados);
        Assert.Contains(idsEnlazados, id => id == tomoNaturalUno || id == tomoNaturalDos);
    }

    [Fact]
    public async Task Normaliza_numero_invalido_y_omite_filas_inconsistentes_sin_tumbar_el_arranque()
    {
        var ruta = RutaNueva();
        Guid tomoValido;
        Guid tomoSinEditorial;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var serieValida = new Serie(Guid.NewGuid(), "Serie Válida", "Editorial V");
            db.Series.Add(serieValida);
            await db.SaveChangesAsync();
            tomoValido = await SembrarHeredadoAsync(db, serieValida.Id, 0, "Rústica", null);

            var serieInvalida = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Series" ("Id", "Titulo", "Editorial")
                VALUES ({serieInvalida}, {"Serie inválida"}, {"   "});
                """);
            tomoSinEditorial = await SembrarHeredadoAsync(db, serieInvalida, 1, null, null);

            Assert.Equal(1, await RecuperacionDeColeccionHeredada.RecuperarAsync(db));
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var ficha = await comprobacion.FichasBiblioteca.AsNoTracking().SingleAsync();
        Assert.Null(ficha.Numero);
        var tomos = await comprobacion.Tomos.AsNoTracking().ToListAsync();
        Assert.NotNull(tomos.Single(tomo => tomo.Id == tomoValido).FichaBibliotecaId);
        var omitido = tomos.Single(tomo => tomo.Id == tomoSinEditorial);
        Assert.Null(omitido.FichaBibliotecaId);
        Assert.Equal(1, omitido.NumeroHeredado);
        Assert.Single(await comprobacion.AsociacionesCuenta.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Un_tomo_duplicado_transfiere_su_codigo_a_la_ficha_existente()
    {
        var ruta = RutaNueva();
        Guid fichaId;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección previa");
            var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra existente");
            var ficha = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial X", 1, "Rústica");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.Add(obra);
            db.FichasBiblioteca.Add(ficha);
            var serie = new Serie(Guid.NewGuid(), "Obra existente", "Editorial X");
            serie.AgregarTomo(ficha.Id);
            db.Series.Add(serie);
            await db.SaveChangesAsync();
            fichaId = ficha.Id;

            await SembrarHeredadoAsync(db, serie.Id, 1, "Rústica", EanDos);
            Assert.Equal(0, await RecuperacionDeColeccionHeredada.RecuperarAsync(db));
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var guardada = await comprobacion.FichasBiblioteca.AsNoTracking()
            .SingleAsync(ficha => ficha.Id == fichaId);
        Assert.Equal(EanDos, guardada.CodigoEan?.Valor);
        Assert.Equal(1, await comprobacion.Tomos.CountAsync());
        Assert.Equal(0, await comprobacion.AsociacionesCuenta.CountAsync());
    }

    [Fact]
    public async Task Un_tomo_con_codigo_lo_transfiere_a_la_ficha_existente_por_clave_natural()
    {
        var ruta = RutaNueva();
        Guid fichaId;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección previa");
            var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra natural");
            var ficha = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial Natural", 2, "Rústica");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.Add(obra);
            db.FichasBiblioteca.Add(ficha);
            var serie = new Serie(Guid.NewGuid(), "Obra natural", "Editorial Natural");
            db.Series.Add(serie);
            await db.SaveChangesAsync();
            fichaId = ficha.Id;

            await SembrarHeredadoAsync(db, serie.Id, 2, "Rústica", EanDos);
            Assert.Equal(1, await RecuperacionDeColeccionHeredada.RecuperarAsync(db));
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var guardada = await comprobacion.FichasBiblioteca.AsNoTracking()
            .SingleAsync(ficha => ficha.Id == fichaId);
        Assert.Equal(EanDos, guardada.CodigoEan?.Valor);
        Assert.Equal(1, await comprobacion.FichasBiblioteca.CountAsync());
        Assert.Equal(1, await comprobacion.Tomos.CountAsync());
        Assert.Equal(fichaId, await comprobacion.Tomos.Select(tomo => tomo.FichaBibliotecaId).SingleAsync());
        var asociacion = await comprobacion.AsociacionesCuenta.AsNoTracking().SingleAsync();
        Assert.Equal(AsociacionCuenta.CuentaDeMigracion, asociacion.CuentaId);
        Assert.True(asociacion.Tengo);
        Assert.False(asociacion.Leido);
    }

    [Fact]
    public async Task Una_clave_natural_ambigua_no_enlaza_una_ficha_existente_al_azar()
    {
        var ruta = RutaNueva();
        Guid fichaUnoId;
        Guid fichaDosId;
        Guid tomoId;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var coleccionUno = new ColeccionBiblioteca(Guid.NewGuid(), "Colección uno");
            var coleccionDos = new ColeccionBiblioteca(Guid.NewGuid(), "Colección dos");
            var obraUno = new ObraBiblioteca(Guid.NewGuid(), coleccionUno.Id, "Obra homónima");
            var obraDos = new ObraBiblioteca(Guid.NewGuid(), coleccionDos.Id, "Obra homónima");
            var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obraUno.Id, "Editorial X", 1, "Rústica");
            var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obraDos.Id, "Editorial X", 1, "Rústica");
            db.ColeccionesBiblioteca.AddRange(coleccionUno, coleccionDos);
            db.ObrasBiblioteca.AddRange(obraUno, obraDos);
            db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
            var serie = new Serie(Guid.NewGuid(), "Obra homónima", "Editorial X");
            db.Series.Add(serie);
            await db.SaveChangesAsync();
            fichaUnoId = fichaUno.Id;
            fichaDosId = fichaDos.Id;
            tomoId = await SembrarHeredadoAsync(db, serie.Id, 1, "Rústica", null);

            Assert.Equal(1, await RecuperacionDeColeccionHeredada.RecuperarAsync(db));
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var coleccionMigrada = await comprobacion.ColeccionesBiblioteca.AsNoTracking()
            .SingleAsync(coleccion => coleccion.Nombre == RecuperacionDeColeccionHeredada.NombreColeccion);
        var obraMigrada = await comprobacion.ObrasBiblioteca.AsNoTracking()
            .SingleAsync(obra => obra.ColeccionId == coleccionMigrada.Id);
        var fichaMigrada = await comprobacion.FichasBiblioteca.AsNoTracking()
            .SingleAsync(ficha => ficha.ObraId == obraMigrada.Id);
        Assert.NotEqual(fichaUnoId, fichaMigrada.Id);
        Assert.NotEqual(fichaDosId, fichaMigrada.Id);
        Assert.Equal(3, await comprobacion.FichasBiblioteca.CountAsync());
        Assert.Equal(
            fichaMigrada.Id,
            await comprobacion.Tomos.AsNoTracking()
                .Where(tomo => tomo.Id == tomoId)
                .Select(tomo => tomo.FichaBibliotecaId)
                .SingleAsync());
        Assert.Equal(
            fichaMigrada.Id,
            await comprobacion.AsociacionesCuenta.AsNoTracking()
                .Select(asociacion => asociacion.FichaBibliotecaId)
                .SingleAsync());
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_carpeta, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private string RutaNueva() => Path.Combine(_carpeta, $"{Guid.NewGuid():N}.db");

    private static async Task<ComictecaDbContext> CrearContextoAsync(string ruta)
    {
        var db = await AbrirContextoAsync(ruta);
        await db.Database.MigrateAsync();
        return db;
    }

    private static Task<ComictecaDbContext> AbrirContextoAsync(string ruta)
    {
        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={ruta}")
            .Options;
        return Task.FromResult(new ComictecaDbContext(opciones));
    }

    private static async Task<Guid> SembrarHeredadoAsync(
        ComictecaDbContext db,
        Guid serieId,
        int? numero,
        string? edicion,
        string? codigo)
    {
        var tomoId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({tomoId}, {serieId}, NULL, {numero}, {edicion}, {codigo});
            """);
        return tomoId;
    }
}
