using System.Globalization;
using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

/// <summary>
/// Pruebas de infraestructura de la conciliación con SQLite temporal migrado:
/// resolución por EAN/ISBN y por título, editorial y número, cuarentena, series
/// vacías, idempotencia, CSV de demostración y ausencia de cambios en Biblioteca.
/// </summary>
public sealed class ConciliacionSqliteTests : IDisposable
{
    private const string EanUno = "9780306406157";
    private const string EanDos = "4006381333931";
    private const string EanTres = "9780804429573";
    private readonly string _carpeta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-conciliacion-{Guid.NewGuid():N}");

    public ConciliacionSqliteTests() => Directory.CreateDirectory(_carpeta);

    [Fact]
    public async Task Heredados_se_enlazan_por_ean_y_por_titulo_editorial_numero_en_el_mismo_tomo()
    {
        var ruta = RutaNueva();
        Guid fichaCodigoId;
        Guid fichaNaturalId;
        Guid tomoCodigoId;
        Guid tomoNaturalId;
        List<FichaCompleta> fichasAntes;

        await using (var db = await CrearContextoAsync(ruta))
        {
            fichaCodigoId = await SembrarFichaAsync(
                db,
                "Obra por código",
                "Editorial Código",
                1,
                "Rústica",
                EanUno);
            fichaNaturalId = await SembrarFichaAsync(
                db,
                "Obra natural",
                "Editorial Natural",
                2,
                "Cartoné",
                null);

            tomoCodigoId = await SembrarHeredadoAsync(
                db,
                "Serie con otro título",
                "Editorial Distinta",
                9,
                "Edición heredada",
                EanUno);
            tomoNaturalId = await SembrarHeredadoAsync(
                db,
                " OBRA NATURAL ",
                " editorial natural ",
                2,
                "Otra edición",
                null);
            fichasAntes = await LeerFichasAsync(db);

            var resultado = await new EfConciliacionColeccion(db).ConciliarAsync([]);

            Assert.True(resultado.Aplicada);
            Assert.Equal(2, resultado.Filas);
            Assert.Equal(2, resultado.Confirmadas);
            Assert.Equal(2, resultado.Enlazadas);
            Assert.Equal(0, resultado.YaEnlazadas);
            Assert.Equal(0, resultado.SinConciliar);
            Assert.Equal(0, resultado.NuevasEnCuarentena);
            Assert.Equal(0, resultado.CuarentenaTotal);
            Assert.Empty(resultado.Errores);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var tomoCodigo = await comprobacion.Tomos.AsNoTracking().SingleAsync(tomo => tomo.Id == tomoCodigoId);
        Assert.Equal(fichaCodigoId, tomoCodigo.FichaBibliotecaId);
        Assert.Null(tomoCodigo.NumeroHeredado);
        Assert.Null(tomoCodigo.EdicionHeredada);
        Assert.Equal(EanUno, tomoCodigo.Codigo?.Valor);

        var tomoNatural = await comprobacion.Tomos.AsNoTracking().SingleAsync(tomo => tomo.Id == tomoNaturalId);
        Assert.Equal(fichaNaturalId, tomoNatural.FichaBibliotecaId);
        Assert.Null(tomoNatural.NumeroHeredado);
        Assert.Null(tomoNatural.EdicionHeredada);
        Assert.Null(tomoNatural.Codigo);

        Assert.Equal(2, await comprobacion.Tomos.CountAsync());
        Assert.Equal(0, await comprobacion.Cuarentena.CountAsync());
        Assert.Equal(fichasAntes, await LeerFichasAsync(comprobacion));
    }

    [Fact]
    public async Task No_resueltas_van_a_cuarentena_y_no_cuentan_como_biblioteca_ni_coleccion()
    {
        var ruta = RutaNueva();
        Guid fichaMixtaId;
        Guid fichaAmbiguaUnoId;
        Guid fichaAmbiguaDosId;

        await using (var db = await CrearContextoAsync(ruta))
        {
            fichaAmbiguaUnoId = await SembrarFichaAsync(
                db,
                "Obra ambigua",
                "Editorial Ambigua",
                3,
                "Rústica",
                null);
            fichaAmbiguaDosId = await SembrarFichaAsync(
                db,
                "Obra ambigua",
                "Editorial Ambigua",
                3,
                "Cartoné",
                null);
            fichaMixtaId = await SembrarFichaAsync(
                db,
                "Obra Mixta",
                "Editorial Mixta",
                1,
                "Rústica",
                EanUno);

            await SembrarHeredadoAsync(db, "Serie Solo Heredada", "Editorial Solo", 1, "Rústica", EanDos);
            await SembrarHeredadoAsync(db, "Obra ambigua", "Editorial Ambigua", 3, null, null);

            var serieMixta = new Serie(Guid.NewGuid(), "Serie Mixta", "Editorial Mixta");
            serieMixta.AgregarTomo(fichaMixtaId);
            db.Series.Add(serieMixta);
            await db.SaveChangesAsync();
            await SembrarHeredadoEnSerieAsync(db, serieMixta.Id, 5, "Tapa dura", null);

            var resultado = await new EfConciliacionColeccion(db).ConciliarAsync(
            [
                new FilaConciliacion(2, "CSV Desconocida", "Editorial CSV", "4", "Rústica", EanTres),
            ]);

            Assert.True(resultado.Aplicada);
            Assert.Equal(4, resultado.Filas);
            Assert.Equal(0, resultado.Confirmadas);
            Assert.Equal(0, resultado.Enlazadas);
            Assert.Equal(4, resultado.SinConciliar);
            Assert.Equal(4, resultado.NuevasEnCuarentena);
            Assert.Equal(0, resultado.CuarentenaYaExistente);
            Assert.Equal(4, resultado.CuarentenaTotal);
            Assert.Empty(resultado.Errores);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(3, await comprobacion.FichasBiblioteca.CountAsync());
        var serieConservada = Assert.Single(await comprobacion.Series.AsNoTracking().ToListAsync());
        Assert.Equal("Serie Mixta", serieConservada.Titulo);
        var tomoConservado = Assert.Single(await comprobacion.Tomos.AsNoTracking().ToListAsync());
        Assert.Equal(fichaMixtaId, tomoConservado.FichaBibliotecaId);

        var cuarentena = await comprobacion.Cuarentena.AsNoTracking().ToListAsync();
        Assert.Equal(4, cuarentena.Count);
        Assert.Contains(cuarentena, fila =>
            fila.Serie == "Serie Solo Heredada" && fila.Numero == 1 && fila.Codigo?.Valor == EanDos);
        Assert.Contains(cuarentena, fila => fila.Serie == "Obra ambigua" && fila.Numero == 3);
        Assert.Contains(cuarentena, fila => fila.Serie == "Serie Mixta" && fila.Numero == 5);
        Assert.Contains(cuarentena, fila =>
            fila.Serie == "CSV Desconocida" && fila.Numero == 4 && fila.Codigo?.Valor == EanTres);

        var leidas = await new EfCuarentenaReader(comprobacion).ListarAsync();
        Assert.Equal(4, leidas.Count);
        Assert.All(leidas, fila => Assert.Equal("sin conciliar", fila.Marca));
        Assert.Contains(leidas, fila => fila.Serie == "CSV Desconocida" && fila.Edicion == "Rústica");
        Assert.Contains(leidas, fila => fila.Serie == "Serie Solo Heredada" && fila.Codigo == EanDos);
        Assert.Contains(leidas, fila => fila.Serie == "CSV Desconocida" && fila.Codigo == EanTres);

        var fichas = await comprobacion.FichasBiblioteca.AsNoTracking().ToListAsync();
        Assert.Contains(fichas, ficha => ficha.Id == fichaAmbiguaUnoId);
        Assert.Contains(fichas, ficha => ficha.Id == fichaAmbiguaDosId);
        Assert.Contains(fichas, ficha => ficha.Id == fichaMixtaId);
    }

    [Fact]
    public async Task La_cuarentena_deduplica_por_codigo_y_no_colapsa_codigos_distintos()
    {
        var ruta = RutaNueva();
        var filasCsv = new List<FilaConciliacion>
        {
            new(2, "Serie Sin Ficha Código", "Editorial Código", "1", "Rústica", EanUno),
            new(3, "serie sin ficha código", " editorial código ", "1", "rústica", EanUno),
            new(4, "Serie Sin Ficha Código", "Editorial Código", "1", "Rústica", EanDos),
        };

        await using (var db = await CrearContextoAsync(ruta))
        {
            var primera = await new EfConciliacionColeccion(db).ConciliarAsync(filasCsv);

            Assert.True(primera.Aplicada);
            Assert.Equal(3, primera.Filas);
            Assert.Equal(0, primera.Confirmadas);
            Assert.Equal(3, primera.SinConciliar);
            Assert.Equal(2, primera.NuevasEnCuarentena);
            Assert.Equal(1, primera.CuarentenaYaExistente);
            Assert.Equal(2, primera.CuarentenaTotal);
            Assert.Empty(primera.Errores);

            var leidas = await new EfCuarentenaReader(db).ListarAsync();
            Assert.Equal(2, leidas.Count);
            Assert.Contains(leidas, fila => fila.Serie == "Serie Sin Ficha Código" && fila.Codigo == EanUno);
            Assert.Contains(leidas, fila => fila.Serie == "Serie Sin Ficha Código" && fila.Codigo == EanDos);

            var repeticion = await new EfConciliacionColeccion(db).ConciliarAsync(filasCsv);

            Assert.True(repeticion.Aplicada);
            Assert.Equal(3, repeticion.SinConciliar);
            Assert.Equal(0, repeticion.NuevasEnCuarentena);
            Assert.Equal(3, repeticion.CuarentenaYaExistente);
            Assert.Equal(2, repeticion.CuarentenaTotal);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var cuarentena = await comprobacion.Cuarentena.AsNoTracking().ToListAsync();
        Assert.Equal(2, cuarentena.Count);
        Assert.Equal(
            [EanDos, EanUno],
            cuarentena
                .Select(fila => fila.Codigo?.Valor)
                .OfType<string>()
                .Order(StringComparer.Ordinal)
                .ToArray());
    }

    [Fact]
    public async Task Resolver_mas_tarde_retira_la_fila_de_cuarentena_y_repetir_sigue_siendo_idempotente()
    {
        var ruta = RutaNueva();
        var filasCsv = new List<FilaConciliacion>
        {
            new(2, "Serie Resuelta Tarde", "Editorial Tarde", "1", "Rústica", EanUno),
            new(3, "Serie Pendiente Tarde", "Editorial Pendiente", "2", "Cartoné", null),
        };
        List<FichaCompleta> fichasAntes;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var primera = await new EfConciliacionColeccion(db).ConciliarAsync(filasCsv);

            Assert.True(primera.Aplicada);
            Assert.Equal(2, primera.Filas);
            Assert.Equal(0, primera.Confirmadas);
            Assert.Equal(2, primera.SinConciliar);
            Assert.Equal(2, primera.NuevasEnCuarentena);
            Assert.Equal(0, primera.CuarentenaYaExistente);
            Assert.Equal(2, primera.CuarentenaTotal);

            await SembrarFichaAsync(
                db,
                "Serie Resuelta Tarde",
                "Editorial Tarde",
                1,
                "Rústica",
                EanUno);
            fichasAntes = await LeerFichasAsync(db);
        }

        await using (var db = await AbrirContextoAsync(ruta))
        {
            var segunda = await new EfConciliacionColeccion(db).ConciliarAsync(filasCsv);

            Assert.True(segunda.Aplicada);
            Assert.Equal(2, segunda.Filas);
            Assert.Equal(1, segunda.Confirmadas);
            Assert.Equal(1, segunda.Enlazadas);
            Assert.Equal(0, segunda.YaEnlazadas);
            Assert.Equal(1, segunda.SinConciliar);
            Assert.Equal(0, segunda.NuevasEnCuarentena);
            Assert.Equal(1, segunda.CuarentenaYaExistente);
            Assert.Equal(1, segunda.CuarentenaTotal);
            Assert.Empty(segunda.Errores);

            var cuarentena = await db.Cuarentena.AsNoTracking().ToListAsync();
            var pendiente = Assert.Single(cuarentena);
            Assert.Equal("Serie Pendiente Tarde", pendiente.Serie);
            Assert.Null(pendiente.Codigo);
            Assert.Equal(fichasAntes, await LeerFichasAsync(db));

            var tercera = await new EfConciliacionColeccion(db).ConciliarAsync(filasCsv);

            Assert.True(tercera.Aplicada);
            Assert.Equal(2, tercera.Filas);
            Assert.Equal(1, tercera.Confirmadas);
            Assert.Equal(0, tercera.Enlazadas);
            Assert.Equal(1, tercera.YaEnlazadas);
            Assert.Equal(1, tercera.SinConciliar);
            Assert.Equal(0, tercera.NuevasEnCuarentena);
            Assert.Equal(1, tercera.CuarentenaYaExistente);
            Assert.Equal(1, tercera.CuarentenaTotal);
            Assert.Empty(tercera.Errores);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(1, await comprobacion.Series.CountAsync());
        Assert.Equal(1, await comprobacion.Tomos.CountAsync());
        Assert.Equal(1, await comprobacion.Cuarentena.CountAsync());
        Assert.Equal("Serie Pendiente Tarde", (await comprobacion.Cuarentena.AsNoTracking().SingleAsync()).Serie);
        Assert.Equal(fichasAntes, await LeerFichasAsync(comprobacion));
    }

    [Fact]
    public async Task Repetir_la_conciliacion_no_duplica_enlaces_series_ni_cuarentena()
    {
        var ruta = RutaNueva();
        Guid fichaCodigoId;
        Guid fichaCsvId;
        List<FichaCompleta> fichasAntes;
        var filasCsv = new List<FilaConciliacion>
        {
            new(2, "Serie CSV Idempotente", "Editorial CSV", "1", "Rústica", EanDos),
            new(3, "Serie CSV Sin Ficha", "Editorial CSV", "2", "Rústica", null),
        };

        await using (var db = await CrearContextoAsync(ruta))
        {
            fichaCodigoId = await SembrarFichaAsync(
                db,
                "Obra Código Idempotente",
                "Editorial Código",
                1,
                "Rústica",
                EanUno);
            fichaCsvId = await SembrarFichaAsync(
                db,
                "Obra CSV Idempotente",
                "Editorial Otra",
                1,
                "Rústica",
                EanDos);
            await SembrarHeredadoAsync(
                db,
                "Serie Heredada Idempotente",
                "Editorial Heredada",
                1,
                "Rústica",
                EanUno);
            fichasAntes = await LeerFichasAsync(db);

            var primera = await new EfConciliacionColeccion(db).ConciliarAsync(filasCsv);

            Assert.True(primera.Aplicada);
            Assert.Equal(3, primera.Filas);
            Assert.Equal(2, primera.Confirmadas);
            Assert.Equal(2, primera.Enlazadas);
            Assert.Equal(0, primera.YaEnlazadas);
            Assert.Equal(1, primera.SinConciliar);
            Assert.Equal(1, primera.NuevasEnCuarentena);
            Assert.Equal(0, primera.CuarentenaYaExistente);
            Assert.Equal(1, primera.CuarentenaTotal);
        }

        Guid tomoCsvId;
        await using (var db = await AbrirContextoAsync(ruta))
        {
            Assert.Equal(2, await db.Series.CountAsync());
            Assert.Equal(2, await db.Tomos.CountAsync());
            Assert.Equal(1, await db.Cuarentena.CountAsync());
            Assert.Equal(fichasAntes, await LeerFichasAsync(db));
            tomoCsvId = (await db.Tomos.AsNoTracking()
                .SingleAsync(tomo => tomo.FichaBibliotecaId == fichaCsvId)).Id;

            var segunda = await new EfConciliacionColeccion(db).ConciliarAsync(filasCsv);

            Assert.True(segunda.Aplicada);
            Assert.Equal(2, segunda.Filas);
            Assert.Equal(1, segunda.Confirmadas);
            Assert.Equal(0, segunda.Enlazadas);
            Assert.Equal(1, segunda.YaEnlazadas);
            Assert.Equal(1, segunda.SinConciliar);
            Assert.Equal(0, segunda.NuevasEnCuarentena);
            Assert.Equal(1, segunda.CuarentenaYaExistente);
            Assert.Equal(1, segunda.CuarentenaTotal);
            Assert.Empty(segunda.Errores);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(2, await comprobacion.Series.CountAsync());
        Assert.Equal(2, await comprobacion.Tomos.CountAsync());
        Assert.Equal(tomoCsvId, (await comprobacion.Tomos.AsNoTracking()
            .SingleAsync(tomo => tomo.FichaBibliotecaId == fichaCsvId)).Id);
        Assert.Equal(1, await comprobacion.Cuarentena.CountAsync());
        Assert.Equal(1, await comprobacion.Tomos.CountAsync(tomo => tomo.FichaBibliotecaId == fichaCodigoId));
        Assert.Equal(fichasAntes, await LeerFichasAsync(comprobacion));
    }

    [Fact]
    public async Task El_csv_de_demostracion_se_concilia_completo_y_repetir_es_idempotente()
    {
        var ruta = RutaNueva();
        var contenido = File.ReadAllText(Path.Combine(RaizDelRepositorio(), "data", "coleccion.csv"));
        var lectura = LectorCsvColeccion.Leer(contenido);
        Assert.Empty(lectura.Errores);
        Assert.Equal(65, lectura.Filas.Count);

        var filas = lectura.Filas
            .Select(fila => new FilaConciliacion(
                fila.Fila,
                fila.Serie,
                fila.Editorial,
                fila.Numero,
                fila.Edicion,
                fila.Codigo))
            .ToList();

        List<FichaCompleta> fichasAntes;
        await using (var db = await CrearContextoAsync(ruta))
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección de demostración");
            db.ColeccionesBiblioteca.Add(coleccion);
            var obras = new Dictionary<string, ObraBiblioteca>(StringComparer.Ordinal);

            foreach (var fila in lectura.Filas)
            {
                var titulo = fila.Serie!.Trim();
                if (!obras.TryGetValue(titulo, out var obra))
                {
                    obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, titulo);
                    obras[titulo] = obra;
                    db.ObrasBiblioteca.Add(obra);
                }

                int? numero = string.IsNullOrWhiteSpace(fila.Numero)
                    ? null
                    : int.Parse(fila.Numero, NumberStyles.None, CultureInfo.InvariantCulture);
                var edicion = string.IsNullOrWhiteSpace(fila.Edicion) ? null : fila.Edicion.Trim();
                db.FichasBiblioteca.Add(new FichaBiblioteca(
                    Guid.NewGuid(),
                    obra.Id,
                    fila.Editorial!.Trim(),
                    numero,
                    edicion));
            }

            await db.SaveChangesAsync();
            fichasAntes = await LeerFichasAsync(db);
            Assert.Equal(65, fichasAntes.Count);

            var primera = await new EfConciliacionColeccion(db).ConciliarAsync(filas);

            Assert.True(primera.Aplicada);
            Assert.Equal(65, primera.Filas);
            Assert.Equal(65, primera.Confirmadas);
            Assert.Equal(65, primera.Enlazadas);
            Assert.Equal(0, primera.YaEnlazadas);
            Assert.Equal(0, primera.SinConciliar);
            Assert.Equal(0, primera.NuevasEnCuarentena);
            Assert.Equal(0, primera.CuarentenaTotal);
            Assert.Empty(primera.Errores);
        }

        await using (var db = await AbrirContextoAsync(ruta))
        {
            Assert.Equal(20, await db.Series.CountAsync());
            Assert.Equal(65, await db.Tomos.CountAsync());
            Assert.Equal(0, await db.Tomos.CountAsync(tomo => tomo.FichaBibliotecaId == null));
            Assert.Equal(0, await db.Cuarentena.CountAsync());
            Assert.Equal(fichasAntes, await LeerFichasAsync(db));

            var segunda = await new EfConciliacionColeccion(db).ConciliarAsync(filas);

            Assert.True(segunda.Aplicada);
            Assert.Equal(65, segunda.Filas);
            Assert.Equal(65, segunda.Confirmadas);
            Assert.Equal(0, segunda.Enlazadas);
            Assert.Equal(65, segunda.YaEnlazadas);
            Assert.Equal(0, segunda.SinConciliar);
            Assert.Equal(0, segunda.NuevasEnCuarentena);
            Assert.Equal(0, segunda.CuarentenaYaExistente);
            Assert.Equal(0, segunda.CuarentenaTotal);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(20, await comprobacion.Series.CountAsync());
        Assert.Equal(65, await comprobacion.Tomos.CountAsync());
        Assert.Equal(0, await comprobacion.Cuarentena.CountAsync());
        Assert.Equal(fichasAntes, await LeerFichasAsync(comprobacion));
    }

    [Fact]
    public async Task Un_lote_invalido_no_aplica_ningun_cambio()
    {
        var ruta = RutaNueva();
        Guid tomoId;
        await using (var db = await CrearContextoAsync(ruta))
        {
            await SembrarFichaAsync(db, "Obra Válida", "Editorial Válida", 1, "Rústica", EanUno);
            tomoId = await SembrarHeredadoAsync(db, "Serie Válida", "Editorial Válida", 1, "Rústica", null);

            var resultado = await new EfConciliacionColeccion(db).ConciliarAsync(
            [
                new FilaConciliacion(2, "Serie Válida", "Editorial Válida", "1", "Rústica", EanUno),
                new FilaConciliacion(3, "Serie Mala", "Editorial Mala", "0", "Rústica", null),
            ]);

            Assert.False(resultado.Aplicada);
            Assert.Equal(0, resultado.Filas);
            var error = Assert.Single(resultado.Errores);
            Assert.Equal(3, error.Fila);
            Assert.Equal("Numero", error.Campo);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var tomo = await comprobacion.Tomos.AsNoTracking().SingleAsync(actual => actual.Id == tomoId);
        Assert.Null(tomo.FichaBibliotecaId);
        Assert.Equal(0, await comprobacion.Cuarentena.CountAsync());
        Assert.Equal(1, await comprobacion.Series.CountAsync());
        Assert.Equal(1, await comprobacion.Tomos.CountAsync());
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

    private static async Task<Guid> SembrarFichaAsync(
        ComictecaDbContext db,
        string titulo,
        string editorial,
        int? numero,
        string? edicion,
        string? ean)
    {
        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), $"Colección {Guid.NewGuid():N}");
        var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, titulo);
        var ficha = new FichaBiblioteca(
            Guid.NewGuid(),
            obra.Id,
            editorial,
            numero,
            edicion,
            ean is null ? null : new CodigoEan(ean));
        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.Add(ficha);
        await db.SaveChangesAsync();
        return ficha.Id;
    }

    private static async Task<Guid> SembrarHeredadoAsync(
        ComictecaDbContext db,
        string tituloSerie,
        string editorialSerie,
        int? numero,
        string? edicion,
        string? codigo)
    {
        var serie = new Serie(Guid.NewGuid(), tituloSerie, editorialSerie);
        db.Series.Add(serie);
        await db.SaveChangesAsync();
        return await SembrarHeredadoEnSerieAsync(db, serie.Id, numero, edicion, codigo);
    }

    private static async Task<Guid> SembrarHeredadoEnSerieAsync(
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

    private static async Task<List<FichaCompleta>> LeerFichasAsync(ComictecaDbContext db)
    {
        var fichas = await db.FichasBiblioteca.AsNoTracking().ToListAsync();
        return fichas
            .OrderBy(ficha => ficha.Id)
            .Select(ficha => new FichaCompleta(
                ficha.Id,
                ficha.ObraId,
                ficha.Editorial,
                ficha.Numero,
                ficha.Edicion,
                ficha.CodigoEan?.Valor))
            .ToList();
    }

    private static string RaizDelRepositorio()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "Comicteca.slnx")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontró la raíz del repositorio desde el directorio de pruebas.");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_carpeta, recursive: true);
    }

    private sealed record FichaCompleta(
        Guid Id,
        Guid ObraId,
        string Editorial,
        int? Numero,
        string? Edicion,
        string? CodigoEan);
}
