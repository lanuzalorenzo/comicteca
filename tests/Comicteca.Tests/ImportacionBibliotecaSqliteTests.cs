using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

/// <summary>
/// Pruebas de infraestructura de la importación de Biblioteca con SQLite temporal
/// migrado: creación, corrección, CSV, duplicados, atomicidad y aislamiento del alta.
/// </summary>
public sealed class ImportacionBibliotecaSqliteTests : IDisposable
{
    private const string EanUno = "9780306406157";
    private const string EanDos = "4006381333931";
    private readonly string _carpeta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-importacion-{Guid.NewGuid():N}");

    public ImportacionBibliotecaSqliteTests() => Directory.CreateDirectory(_carpeta);

    [Fact]
    public async Task Importacion_csv_valida_crea_coleccion_obra_y_fichas()
    {
        var ruta = RutaNueva();
        const string csv = """
            Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan
            Colección A,"Un invierno largo, muy largo",Editorial X,1,Rústica,9780306406157
            Colección A,"Un invierno largo, muy largo",Editorial X,2,,
            """;

        await using (var db = await CrearContextoAsync(ruta))
        {
            var resultado = await new EfMantenimientoBiblioteca(db).ImportarCsvAsync(csv);

            Assert.True(resultado.Importada);
            Assert.Equal(2, resultado.Creadas);
            Assert.Equal(0, resultado.Corregidas);
            Assert.Empty(resultado.Errores);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var coleccion = Assert.Single(await comprobacion.ColeccionesBiblioteca.AsNoTracking().ToListAsync());
        Assert.Equal("Colección A", coleccion.Nombre);
        var obra = Assert.Single(await comprobacion.ObrasBiblioteca.AsNoTracking().ToListAsync());
        Assert.Equal("Un invierno largo, muy largo", obra.Titulo);
        Assert.Equal(coleccion.Id, obra.ColeccionId);

        var fichas = await comprobacion.FichasBiblioteca.AsNoTracking().OrderBy(ficha => ficha.Numero).ToListAsync();
        Assert.Equal(2, fichas.Count);
        Assert.All(fichas, ficha => Assert.Equal(obra.Id, ficha.ObraId));
        Assert.Equal(1, fichas[0].Numero);
        Assert.Equal("Rústica", fichas[0].Edicion);
        Assert.Equal(EanUno, fichas[0].CodigoEan?.Valor);
        Assert.Equal(2, fichas[1].Numero);
        Assert.Null(fichas[1].Edicion);
        Assert.Null(fichas[1].CodigoEan);
    }

    [Fact]
    public async Task Importacion_corrige_numero_y_edicion_identificando_por_ean_sin_duplicar()
    {
        var ruta = RutaNueva();
        Guid fichaId;
        await using (var db = await CrearContextoAsync(ruta))
        {
            fichaId = await SembrarFichaEnlazadaAsync(
                db,
                "Colección A",
                "Obra A",
                "Editorial X",
                1,
                "Rústica",
                EanUno);

            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial X", "2", "Cartoné", EanUno)
            ]);

            Assert.True(resultado.Importada);
            Assert.Equal(0, resultado.Creadas);
            Assert.Equal(1, resultado.Corregidas);
            Assert.Empty(resultado.Errores);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var ficha = Assert.Single(await comprobacion.FichasBiblioteca.AsNoTracking().ToListAsync());
        Assert.Equal(fichaId, ficha.Id);
        Assert.Equal(2, ficha.Numero);
        Assert.Equal("Cartoné", ficha.Edicion);
        Assert.Equal(EanUno, ficha.CodigoEan?.Valor);
        Assert.Equal(1, await comprobacion.ColeccionesBiblioteca.CountAsync());
        Assert.Equal(1, await comprobacion.ObrasBiblioteca.CountAsync());
        var tomo = Assert.Single(await comprobacion.Tomos.AsNoTracking().ToListAsync());
        Assert.Equal(EanUno, tomo.Codigo?.Valor);
    }

    [Fact]
    public async Task Importacion_corrige_ean_por_clave_natural_y_actualiza_el_tomo_enlazado()
    {
        var ruta = RutaNueva();
        Guid fichaId;
        await using (var db = await CrearContextoAsync(ruta))
        {
            fichaId = await SembrarFichaEnlazadaAsync(
                db,
                "Colección A",
                "Obra A",
                "Editorial X",
                1,
                "Rústica",
                EanUno);

            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial X", "1", "Rústica", EanDos)
            ]);

            Assert.True(resultado.Importada);
            Assert.Equal(0, resultado.Creadas);
            Assert.Equal(1, resultado.Corregidas);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var ficha = Assert.Single(await comprobacion.FichasBiblioteca.AsNoTracking().ToListAsync());
        Assert.Equal(fichaId, ficha.Id);
        Assert.Equal(EanDos, ficha.CodigoEan?.Valor);
        var tomo = Assert.Single(await comprobacion.Tomos.AsNoTracking().ToListAsync());
        Assert.Equal(fichaId, tomo.FichaBibliotecaId);
        Assert.Equal(EanDos, tomo.Codigo?.Valor);
    }

    [Fact]
    public async Task Importacion_corrige_titulo_y_coleccion_y_poda_obra_y_coleccion_antiguas()
    {
        var ruta = RutaNueva();
        Guid fichaId;
        await using (var db = await CrearContextoAsync(ruta))
        {
            fichaId = await SembrarFichaEnlazadaAsync(
                db,
                "Colección A",
                "Obra A",
                "Editorial X",
                1,
                "Rústica",
                EanUno);

            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección B", "Obra B", "Editorial X", "1", "Rústica", EanUno)
            ]);

            Assert.True(resultado.Importada);
            Assert.Equal(0, resultado.Creadas);
            Assert.Equal(1, resultado.Corregidas);
            Assert.Empty(resultado.Errores);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var coleccion = Assert.Single(await comprobacion.ColeccionesBiblioteca.AsNoTracking().ToListAsync());
        Assert.Equal("Colección B", coleccion.Nombre);
        var obra = Assert.Single(await comprobacion.ObrasBiblioteca.AsNoTracking().ToListAsync());
        Assert.Equal("Obra B", obra.Titulo);
        Assert.Equal(coleccion.Id, obra.ColeccionId);
        var ficha = Assert.Single(await comprobacion.FichasBiblioteca.AsNoTracking().ToListAsync());
        Assert.Equal(fichaId, ficha.Id);
        Assert.Equal(obra.Id, ficha.ObraId);
    }

    [Fact]
    public async Task Reimportar_la_misma_fila_no_duplica_y_corrige_la_ficha_existente()
    {
        var ruta = RutaNueva();
        var fila = new FilaImportacionBiblioteca(
            2,
            "Colección A",
            "Obra A",
            "Editorial X",
            "1",
            "Rústica",
            EanUno);

        await using (var db = await CrearContextoAsync(ruta))
        {
            var mantenimiento = new EfMantenimientoBiblioteca(db);
            var primera = await mantenimiento.ImportarAsync([fila]);
            Assert.True(primera.Importada);
            Assert.Equal(1, primera.Creadas);

            var segunda = await mantenimiento.ImportarAsync([fila]);
            Assert.True(segunda.Importada);
            Assert.Equal(0, segunda.Creadas);
            Assert.Equal(1, segunda.Corregidas);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(1, await comprobacion.ColeccionesBiblioteca.CountAsync());
        Assert.Equal(1, await comprobacion.ObrasBiblioteca.CountAsync());
        Assert.Equal(1, await comprobacion.FichasBiblioteca.CountAsync());
    }

    [Fact]
    public async Task Importacion_con_duplicado_en_lote_no_escribe_nada()
    {
        var ruta = RutaNueva();
        await using (var db = await CrearContextoAsync(ruta))
        {
            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial X", "1", "Rústica", EanUno),
                new FilaImportacionBiblioteca(3, "Colección A", "Obra B", "Editorial X", "1", "Rústica", EanUno),
            ]);

            Assert.False(resultado.Importada);
            Assert.Equal(0, resultado.Creadas);
            Assert.Equal(0, resultado.Corregidas);
            var error = Assert.Single(resultado.Errores);
            Assert.Equal(3, error.Fila);
            Assert.Equal("CodigoEan", error.Campo);
            Assert.Contains("lote", error.Motivo, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await db.ColeccionesBiblioteca.CountAsync());
            Assert.Equal(0, await db.ObrasBiblioteca.CountAsync());
            Assert.Equal(0, await db.FichasBiblioteca.CountAsync());
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(0, await comprobacion.FichasBiblioteca.CountAsync());
    }

    [Fact]
    public async Task Importacion_con_duplicado_contra_la_base_se_rechaza_sin_cambios()
    {
        var ruta = RutaNueva();
        await using (var db = await CrearContextoAsync(ruta))
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección A");
            var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra A");
            var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial X", 1, "Rústica", new CodigoEan(EanUno));
            var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial X", 2, "Rústica", new CodigoEan(EanDos));
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.Add(obra);
            db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
            await db.SaveChangesAsync();

            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial X", "2", "Rústica", EanUno)
            ]);

            Assert.False(resultado.Importada);
            var error = Assert.Single(resultado.Errores);
            Assert.Equal(2, error.Fila);
            Assert.Equal("CodigoEan", error.Campo);
            Assert.Contains("Duplicado contra la biblioteca", error.Motivo, StringComparison.Ordinal);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        var fichas = await comprobacion.FichasBiblioteca.AsNoTracking().OrderBy(ficha => ficha.Numero).ToListAsync();
        Assert.Equal(2, fichas.Count);
        Assert.Equal(1, fichas[0].Numero);
        Assert.Equal(EanUno, fichas[0].CodigoEan?.Valor);
        Assert.Equal(2, fichas[1].Numero);
        Assert.Equal(EanDos, fichas[1].CodigoEan?.Valor);
    }

    [Fact]
    public async Task Importacion_con_campo_obligatorio_ausente_no_escribe_nada()
    {
        var ruta = RutaNueva();
        await using (var db = await CrearContextoAsync(ruta))
        {
            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial X", "1", "Rústica", null),
                new FilaImportacionBiblioteca(3, "Colección A", "Obra B", "   ", "1", null, null),
            ]);

            Assert.False(resultado.Importada);
            var error = Assert.Single(resultado.Errores);
            Assert.Equal(3, error.Fila);
            Assert.Equal("Editorial", error.Campo);
            Assert.Contains("obligatoria", error.Motivo, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await db.FichasBiblioteca.CountAsync());
        }
    }

    [Fact]
    public async Task Importacion_con_numero_incoherente_no_escribe_nada()
    {
        var ruta = RutaNueva();
        await using (var db = await CrearContextoAsync(ruta))
        {
            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial X", "1", "Rústica", null),
                new FilaImportacionBiblioteca(3, "Colección A", "Obra A", "Editorial X", "0", "Rústica", null),
            ]);

            Assert.False(resultado.Importada);
            var error = Assert.Single(resultado.Errores);
            Assert.Equal(3, error.Fila);
            Assert.Equal("Numero", error.Campo);
            Assert.Contains("entero positivo", error.Motivo, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await db.FichasBiblioteca.CountAsync());
        }
    }

    [Fact]
    public async Task Importacion_con_fallo_de_base_revierte_toda_la_transaccion()
    {
        var ruta = RutaNueva();
        await using (var db = await CrearContextoAsync(ruta))
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER fallo_importacion BEFORE INSERT ON FichasBiblioteca
                WHEN NEW.Editorial = 'Fallar'
                BEGIN
                    SELECT RAISE(ABORT, 'fallo de prueba');
                END;
                """);

            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial Buena", "1", "Rústica", EanUno),
                new FilaImportacionBiblioteca(3, "Colección A", "Obra A", "Fallar", "1", "Rústica", EanDos),
            ]);

            Assert.False(resultado.Importada);
            var error = Assert.Single(resultado.Errores);
            Assert.Equal("Importación", error.Campo);
            Assert.Contains("no se aplicó ningún cambio", error.Motivo, StringComparison.OrdinalIgnoreCase);
        }

        await using var comprobacion = await AbrirContextoAsync(ruta);
        Assert.Equal(0, await comprobacion.ColeccionesBiblioteca.CountAsync());
        Assert.Equal(0, await comprobacion.ObrasBiblioteca.CountAsync());
        Assert.Equal(0, await comprobacion.FichasBiblioteca.CountAsync());
    }

    [Theory]
    [InlineData("Otra,Cosa\nX,Y\n", 1, "Cabecera")]
    [InlineData("Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan\nSolo,Una\n", 2, "Fila")]
    public async Task Importacion_csv_mal_formada_se_rechaza_sin_escribir(
        string csv,
        int filaEsperada,
        string campoEsperado)
    {
        var ruta = RutaNueva();
        await using var db = await CrearContextoAsync(ruta);

        var resultado = await new EfMantenimientoBiblioteca(db).ImportarCsvAsync(csv);

        Assert.False(resultado.Importada);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(filaEsperada, error.Fila);
        Assert.Equal(campoEsperado, error.Campo);
        Assert.Equal(0, await db.FichasBiblioteca.CountAsync());
    }

    [Fact]
    public async Task El_mantenimiento_no_es_accesible_desde_el_alta_de_la_coleccion()
    {
        Assert.DoesNotContain(
            typeof(EfSerieWriter).GetInterfaces(),
            interfaz => interfaz == typeof(IMantenimientoBiblioteca));

        var ruta = RutaNueva();
        await using var db = await CrearContextoAsync(ruta);
        var escritor = new EfSerieWriter(db);
        var serieId = await escritor.CrearSerieAsync("Serie Suelta", "Editorial X");
        Assert.NotNull(serieId);

        var alta = await escritor.AgregarTomoAsync(serieId.Value, Guid.NewGuid());

        Assert.Equal(EstadoAltaTomo.NoEncontrado, alta.Estado);
        Assert.Equal(0, await db.ColeccionesBiblioteca.CountAsync());
        Assert.Equal(0, await db.ObrasBiblioteca.CountAsync());
        Assert.Equal(0, await db.FichasBiblioteca.CountAsync());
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

    private static async Task<Guid> SembrarFichaEnlazadaAsync(
        ComictecaDbContext db,
        string nombreColeccion,
        string titulo,
        string editorial,
        int? numero,
        string? edicion,
        string? ean)
    {
        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), nombreColeccion);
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

        var serie = new Serie(Guid.NewGuid(), "Serie Enlazada", editorial);
        serie.AgregarTomo(ficha.Id, ficha.CodigoEan);
        db.Series.Add(serie);

        await db.SaveChangesAsync();
        return ficha.Id;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_carpeta, recursive: true);
    }
}
