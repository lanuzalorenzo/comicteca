using Comicteca.Domain;
using Comicteca.Infrastructure;
using Comicteca.Infrastructure.SqlServer;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Comicteca.Tests;

/// <summary>
/// Comprueba el esquema migrado de SQLite y el script de migraciones de Azure SQL sin
/// necesitar un servidor: tablas de Biblioteca, referencia nullable en `Tomos` para filas
/// heredadas, cuarentena vacía y los índices únicos normalizados.
/// </summary>
public sealed class EsquemaBibliotecaTests : IDisposable
{
    private const string EanUno = "9780306406157";
    private readonly string _carpeta = Path.Combine(Path.GetTempPath(), $"comicteca-esquema-{Guid.NewGuid():N}");

    public EsquemaBibliotecaTests() => Directory.CreateDirectory(_carpeta);

    [Fact]
    public async Task La_migracion_SQLite_crea_las_tablas_y_los_indices_de_Biblioteca()
    {
        await using var db = await CrearContextoMigradoAsync();

        var tablas = await ConsultarNombresAsync(
            db,
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'");
        Assert.Contains("ColeccionesBiblioteca", tablas);
        Assert.Contains("ObrasBiblioteca", tablas);
        Assert.Contains("FichasBiblioteca", tablas);
        Assert.Contains("Cuarentena", tablas);

        var columnasTomos = await ConsultarColumnasAsync(db, "Tomos");
        Assert.False(columnasTomos["FichaBibliotecaId"].NoNulo);
        Assert.False(columnasTomos["Codigo"].NoNulo);
        Assert.True(columnasTomos.ContainsKey("NumeroHeredado"));
        Assert.True(columnasTomos.ContainsKey("EdicionHeredada"));
        Assert.False(columnasTomos.ContainsKey("Numero"));
        Assert.False(columnasTomos.ContainsKey("Edicion"));

        var columnasFichas = await ConsultarColumnasAsync(db, "FichasBiblioteca");
        Assert.True(columnasFichas["EditorialNormalizada"].NoNulo);
        Assert.True(columnasFichas["NumeroNormalizado"].NoNulo);
        Assert.True(columnasFichas["EdicionNormalizada"].NoNulo);

        var columnasCuarentena = await ConsultarColumnasAsync(db, "Cuarentena");
        Assert.True(columnasCuarentena.ContainsKey("Codigo"));
        Assert.False(columnasCuarentena["Codigo"].NoNulo);

        var clavesAjenasTomos = await ConsultarClavesAjenasAsync(db, "Tomos");
        Assert.Contains(clavesAjenasTomos, clave => clave.Tabla == "FichasBiblioteca" && clave.Desde == "FichaBibliotecaId");
        Assert.Empty(await ConsultarClavesAjenasAsync(db, "Cuarentena"));

        var indicesTomos = await ConsultarIndicesAsync(db, "Tomos");
        Assert.True(indicesTomos["IX_Tomos_FichaBibliotecaId"].Unico);
        Assert.True(indicesTomos["IX_Tomos_FichaBibliotecaId"].Parcial);
        Assert.True(indicesTomos["IX_Tomos_Codigo"].Unico);
        Assert.True(indicesTomos["IX_Tomos_Codigo"].Parcial);

        var indicesFichas = await ConsultarIndicesAsync(db, "FichasBiblioteca");
        Assert.True(indicesFichas["IX_FichasBiblioteca_CodigoEan"].Unico);
        Assert.True(indicesFichas["IX_FichasBiblioteca_CodigoEan"].Parcial);
        Assert.True(indicesFichas[
            "IX_FichasBiblioteca_ObraId_EditorialNormalizada_NumeroNormalizado_EdicionNormalizada"].Unico);
        Assert.False(indicesFichas[
            "IX_FichasBiblioteca_ObraId_EditorialNormalizada_NumeroNormalizado_EdicionNormalizada"].Parcial);
        Assert.False(indicesFichas.ContainsKey("IX_FichasBiblioteca_ObraId_Editorial_Numero_Edicion"));
    }

    [Fact]
    public async Task La_migracion_SQLite_crea_las_tablas_de_procedencia_con_indices_y_claves_ajenas()
    {
        await using var db = await CrearContextoMigradoAsync();

        var tablas = await ConsultarNombresAsync(
            db,
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'");
        Assert.Contains("FuentesCatalogo", tablas);
        Assert.Contains("MapeosExternos", tablas);
        Assert.Contains("CorreccionesLocales", tablas);
        Assert.Contains("EjecucionesSincronizacion", tablas);
        Assert.Contains("ConflictosSincronizacion", tablas);

        var indicesFuentes = await ConsultarIndicesAsync(db, "FuentesCatalogo");
        Assert.True(indicesFuentes["IX_FuentesCatalogo_Alias"].Unico);
        Assert.False(indicesFuentes["IX_FuentesCatalogo_Alias"].Parcial);

        var indicesMapeos = await ConsultarIndicesAsync(db, "MapeosExternos");
        Assert.True(indicesMapeos["IX_MapeosExternos_AliasFuente_IdentificadorExterno"].Unico);
        Assert.False(indicesMapeos["IX_MapeosExternos_AliasFuente_IdentificadorExterno"].Parcial);
        Assert.False(indicesMapeos["IX_MapeosExternos_FichaBibliotecaId"].Unico);
        var clavesMapeos = await ConsultarClavesAjenasAsync(db, "MapeosExternos");
        Assert.Contains(
            clavesMapeos,
            clave => clave.Tabla == "FichasBiblioteca" && clave.Desde == "FichaBibliotecaId");

        var indicesCorrecciones = await ConsultarIndicesAsync(db, "CorreccionesLocales");
        Assert.True(indicesCorrecciones["IX_CorreccionesLocales_FichaBibliotecaId"].Unico);
        var clavesCorrecciones = await ConsultarClavesAjenasAsync(db, "CorreccionesLocales");
        Assert.Contains(
            clavesCorrecciones,
            clave => clave.Tabla == "FichasBiblioteca" && clave.Desde == "FichaBibliotecaId");

        var indicesEjecuciones = await ConsultarIndicesAsync(db, "EjecucionesSincronizacion");
        Assert.False(indicesEjecuciones["IX_EjecucionesSincronizacion_AliasFuente_FechaInicioUtc"].Unico);
        Assert.Empty(await ConsultarClavesAjenasAsync(db, "EjecucionesSincronizacion"));

        var indicesConflictos = await ConsultarIndicesAsync(db, "ConflictosSincronizacion");
        Assert.False(indicesConflictos[
            "IX_ConflictosSincronizacion_AliasFuente_IdentificadorExterno_Estado"].Unico);
        Assert.False(indicesConflictos["IX_ConflictosSincronizacion_FichaBibliotecaId"].Unico);
        var clavesConflictos = await ConsultarClavesAjenasAsync(db, "ConflictosSincronizacion");
        Assert.Contains(
            clavesConflictos,
            clave => clave.Tabla == "FichasBiblioteca" && clave.Desde == "FichaBibliotecaId");
    }

    [Fact]
    public async Task La_migracion_SQLite_crea_AsociacionesCuenta_con_indices_y_clave_ajena()
    {
        await using var db = await CrearContextoMigradoAsync();

        var tablas = await ConsultarNombresAsync(
            db,
            "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'");
        Assert.Contains("AsociacionesCuenta", tablas);

        var columnas = await ConsultarColumnasAsync(db, "AsociacionesCuenta");
        Assert.True(columnas["CuentaId"].NoNulo);
        Assert.True(columnas["FichaBibliotecaId"].NoNulo);
        Assert.True(columnas["Tengo"].NoNulo);
        Assert.True(columnas["Leido"].NoNulo);

        var clavesAjenas = await ConsultarClavesAjenasAsync(db, "AsociacionesCuenta");
        Assert.Contains(clavesAjenas, clave => clave.Tabla == "FichasBiblioteca" && clave.Desde == "FichaBibliotecaId");
        Assert.Empty(await ConsultarClavesAjenasAsync(db, "Cuarentena"));

        var indices = await ConsultarIndicesAsync(db, "AsociacionesCuenta");
        Assert.True(indices["IX_AsociacionesCuenta_CuentaId_FichaBibliotecaId"].Unico);
        Assert.False(indices["IX_AsociacionesCuenta_CuentaId_FichaBibliotecaId"].Parcial);
        Assert.False(indices["IX_AsociacionesCuenta_FichaBibliotecaId"].Unico);
    }

    [Fact]
    public async Task AsociacionesCuenta_exige_ficha_existente_y_no_duplica_cuenta_y_ficha()
    {
        await using var db = await CrearContextoMigradoAsync();
        var (fichaUno, _) = await CrearFichasAsync(db, 1);

        db.AsociacionesCuenta.Add(
            new AsociacionCuenta(Guid.NewGuid(), "cuenta-real", fichaUno.Id, true, false));
        await db.SaveChangesAsync();

        db.AsociacionesCuenta.Add(
            new AsociacionCuenta(Guid.NewGuid(), "cuenta-real", fichaUno.Id, false, true));
        var duplicada = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains(
            "UNIQUE constraint failed: AsociacionesCuenta.CuentaId, AsociacionesCuenta.FichaBibliotecaId",
            duplicada.InnerException!.Message,
            StringComparison.Ordinal);

        // La asociación no se pudo guardar: se descarta del contexto antes de seguir.
        db.ChangeTracker.Clear();

        db.AsociacionesCuenta.Add(
            new AsociacionCuenta(Guid.NewGuid(), "cuenta-real", Guid.NewGuid(), true, false));
        var inexistente = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("FOREIGN KEY constraint failed", inexistente.InnerException!.Message, StringComparison.Ordinal);

        // Borrar la ficha con asociación queda restringido.
        db.ChangeTracker.Clear();
        db.FichasBiblioteca.Remove(await db.FichasBiblioteca.SingleAsync(ficha => ficha.Id == fichaUno.Id));
        var restringida = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("FOREIGN KEY constraint failed", restringida.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_migracion_pasa_los_tomos_enlazados_a_asociacion_con_tengo_y_sin_leido()
    {
        var ruta = RutaNueva();
        await using var db = await CrearContextoMigradoAsync(ruta, hasta: "20261222104951_CodigoEnCuarentena");
        var (fichaUno, fichaDos) = await CrearFichasAsync(db, 1, 2);

        var serie = new Serie(Guid.NewGuid(), "Serie Previa", "Editorial Z");
        serie.AgregarTomo(fichaUno.Id);
        db.Series.Add(serie);
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({Guid.NewGuid()}, {serie.Id}, NULL, 3, NULL, NULL);
            """);

        await db.Database.MigrateAsync();

        var asociaciones = await db.AsociacionesCuenta.AsNoTracking().ToListAsync();
        var asociacion = Assert.Single(asociaciones);
        Assert.Equal(fichaUno.Id, asociacion.FichaBibliotecaId);
        Assert.NotEqual(Guid.Empty, asociacion.Id);
        Assert.Equal(AsociacionCuenta.CuentaDeMigracion, asociacion.CuentaId);
        Assert.True(asociacion.Tengo);
        Assert.False(asociacion.Leido);
        Assert.DoesNotContain(asociaciones, otra => otra.FichaBibliotecaId == fichaDos.Id);
    }

    [Fact]
    public async Task Ficha_nullable_en_base_permite_heredados_pero_FK_y_dominio_exigen_ficha()
    {
        await using var db = await CrearContextoMigradoAsync();
        var serie = new Serie(Guid.NewGuid(), "Serie Legada", "Editorial Z");
        db.Series.Add(serie);
        await db.SaveChangesAsync();

        // La columna nullable conserva filas heredadas sin ficha hasta la conciliación.
        var filaLegada = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({filaLegada}, {serie.Id}, NULL, 1, NULL, NULL);
            """);
        Assert.True(await db.Tomos.AsNoTracking().AnyAsync(tomo => tomo.Id == filaLegada));

        var fichaInexistente = await Assert.ThrowsAsync<SqliteException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
                VALUES ({Guid.NewGuid()}, {serie.Id}, {Guid.NewGuid()}, 2, NULL, NULL);
                """));
        Assert.Contains("FOREIGN KEY constraint failed", fichaInexistente.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_referencia_a_ficha_es_unica_en_Tomos()
    {
        await using var db = await CrearContextoMigradoAsync();
        var (fichaUno, _) = await CrearFichasAsync(db, 1);
        var fichaId = fichaUno.Id;

        var serieUno = new Serie(Guid.NewGuid(), "Serie Uno", "Editorial Z");
        serieUno.AgregarTomo(fichaId);
        db.Series.Add(serieUno);
        await db.SaveChangesAsync();

        var serieDos = new Serie(Guid.NewGuid(), "Serie Dos", "Editorial Z");
        serieDos.AgregarTomo(fichaId);
        db.Series.Add(serieDos);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("UNIQUE constraint failed: Tomos.FichaBibliotecaId", error.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Varias_filas_heredadas_sin_ficha_no_chocan_en_el_indice_unico_filtrado()
    {
        await using var db = await CrearContextoMigradoAsync();
        var serie = new Serie(Guid.NewGuid(), "Serie Heredada Múltiple", "Editorial Z");
        db.Series.Add(serie);
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({Guid.NewGuid()}, {serie.Id}, NULL, 1, NULL, NULL);
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({Guid.NewGuid()}, {serie.Id}, NULL, 2, NULL, NULL);
            """);

        Assert.Equal(2, await db.Tomos.AsNoTracking().CountAsync(tomo => tomo.FichaBibliotecaId == null));
    }

    [Fact]
    public async Task Codigo_EAN_de_Tomos_es_unico_solo_cuando_esta_presente()
    {
        var ruta = RutaNueva();
        await using var db = await CrearContextoMigradoAsync(ruta);
        var (fichaUno, fichaDos) = await CrearFichasAsync(db, 1, 2);
        var codigo = new CodigoEan(EanUno);

        var serie = new Serie(Guid.NewGuid(), "Serie Con Codigos", "Editorial Z");
        serie.AgregarTomo(fichaUno.Id, codigo);
        serie.AgregarTomo(fichaDos.Id);
        db.Series.Add(serie);
        await db.SaveChangesAsync();

        await using (var segundo = await CrearContextoMigradoAsync(ruta))
        {
            var (fichaTres, _) = await CrearFichasAsync(segundo, 3, 4);
            var otraSerie = new Serie(Guid.NewGuid(), "Serie Con Codigo Duplicado", "Editorial Z");
            otraSerie.AgregarTomo(fichaTres.Id, new CodigoEan(EanUno));
            segundo.Series.Add(otraSerie);

            var error = await Assert.ThrowsAsync<DbUpdateException>(() => segundo.SaveChangesAsync());
            Assert.Contains("UNIQUE constraint failed: Tomos.Codigo", error.InnerException!.Message, StringComparison.Ordinal);
        }

        await using var tercero = await CrearContextoMigradoAsync(ruta);
        var (fichaCinco, fichaSeis) = await CrearFichasAsync(tercero, 5, 6);
        var serieSinCodigos = new Serie(Guid.NewGuid(), "Serie Sin Codigos", "Editorial Z");
        serieSinCodigos.AgregarTomo(fichaCinco.Id);
        serieSinCodigos.AgregarTomo(fichaSeis.Id);
        tercero.Series.Add(serieSinCodigos);
        await tercero.SaveChangesAsync();

        Assert.Equal(2, await tercero.Tomos.CountAsync(
            tomo => tomo.SerieId == serieSinCodigos.Id && tomo.Codigo == null));
    }

    [Fact]
    public async Task FichasBiblioteca_rechaza_codigo_y_edicion_duplicados()
    {
        var ruta = RutaNueva();
        var obraId = Guid.NewGuid();
        await using (var db = await CrearContextoMigradoAsync(ruta))
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Duplicados");
            var obra = new ObraBiblioteca(obraId, coleccion.Id, "Obra Duplicada");
            var ficha = new FichaBiblioteca(
                Guid.NewGuid(),
                obraId,
                "Editorial Z",
                1,
                "Rústica",
                new CodigoEan(EanUno));
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.Add(obra);
            db.FichasBiblioteca.Add(ficha);
            await db.SaveChangesAsync();
        }

        await using (var codigo = await CrearContextoMigradoAsync(ruta))
        {
            codigo.FichasBiblioteca.Add(new FichaBiblioteca(
                Guid.NewGuid(),
                obraId,
                "Editorial Z",
                2,
                "Rústica",
                new CodigoEan(EanUno)));

            var error = await Assert.ThrowsAsync<DbUpdateException>(() => codigo.SaveChangesAsync());
            Assert.Contains("UNIQUE constraint failed: FichasBiblioteca.CodigoEan", error.InnerException!.Message, StringComparison.Ordinal);
        }

        await using (var edicion = await CrearContextoMigradoAsync(ruta))
        {
            edicion.FichasBiblioteca.Add(new FichaBiblioteca(
                Guid.NewGuid(),
                obraId,
                "editorial z",
                1,
                "rústica"));

            var error = await Assert.ThrowsAsync<DbUpdateException>(() => edicion.SaveChangesAsync());
            Assert.Contains(
                "UNIQUE constraint failed: FichasBiblioteca.ObraId, FichasBiblioteca.EditorialNormalizada, FichasBiblioteca.NumeroNormalizado, FichasBiblioteca.EdicionNormalizada",
                error.InnerException!.Message,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task FichasBiblioteca_indice_unico_iguala_numero_y_edicion_nulos()
    {
        var ruta = RutaNueva();
        var obraId = Guid.NewGuid();
        await using (var db = await CrearContextoMigradoAsync(ruta))
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Nulos");
            var obra = new ObraBiblioteca(obraId, coleccion.Id, "Obra Nulos");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.Add(obra);
            db.FichasBiblioteca.Add(new FichaBiblioteca(Guid.NewGuid(), obraId, "Editorial Z", null, null));
            await db.SaveChangesAsync();
        }

        await using (var duplicada = await CrearContextoMigradoAsync(ruta))
        {
            duplicada.FichasBiblioteca.Add(new FichaBiblioteca(Guid.NewGuid(), obraId, "EDITORIAL Z", null, "  "));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => duplicada.SaveChangesAsync());
            Assert.Contains(
                "UNIQUE constraint failed: FichasBiblioteca.ObraId, FichasBiblioteca.EditorialNormalizada, FichasBiblioteca.NumeroNormalizado, FichasBiblioteca.EdicionNormalizada",
                error.InnerException!.Message,
                StringComparison.Ordinal);
        }

        await using (var conNumero = await CrearContextoMigradoAsync(ruta))
        {
            conNumero.FichasBiblioteca.Add(new FichaBiblioteca(Guid.NewGuid(), obraId, "Editorial Z", 3, null));
            await conNumero.SaveChangesAsync();
        }

        await using (var numeroDuplicado = await CrearContextoMigradoAsync(ruta))
        {
            numeroDuplicado.FichasBiblioteca.Add(new FichaBiblioteca(Guid.NewGuid(), obraId, "Editorial Z", 3, null));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => numeroDuplicado.SaveChangesAsync());
            Assert.Contains(
                "UNIQUE constraint failed: FichasBiblioteca.ObraId, FichasBiblioteca.EditorialNormalizada, FichasBiblioteca.NumeroNormalizado, FichasBiblioteca.EdicionNormalizada",
                error.InnerException!.Message,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task El_lector_deriva_numero_y_edicion_de_la_ficha_y_usa_los_heredados_solo_sin_ficha()
    {
        await using var db = await CrearContextoMigradoAsync();
        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Lectura");
        var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Lectura");
        var ficha = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial Z", 4, "Cartoné");
        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.Add(ficha);

        var serie = new Serie(Guid.NewGuid(), "Serie Mixta", "Editorial Z");
        serie.AgregarTomo(ficha.Id);
        db.Series.Add(serie);
        await db.SaveChangesAsync();

        var legadoId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
            VALUES ({legadoId}, {serie.Id}, NULL, 2, {"Rústica"}, NULL);
            """);
        db.ChangeTracker.Clear();

        var detalle = await new EfSerieReader(db).ObtenerAsync(serie.Id);

        Assert.NotNull(detalle);
        Assert.Equal([2, 4], detalle.Numeros);
        Assert.Equal(["Rústica", "Cartoné"], detalle.Tomos.Select(tomo => tomo.Edicion));
        Assert.Equal(legadoId, detalle.Tomos[0].Id);
    }

    [Fact]
    public async Task La_migracion_conserva_las_filas_heredadas_en_Tomos_y_deja_cuarentena_vacia()
    {
        var ruta = RutaNueva();
        var opciones = Opciones(ruta);
        await using var db = new ComictecaDbContext(opciones);
        var anterior = db.Database.GetMigrations()
            .Single(migracion => migracion.EndsWith("_Auditoria", StringComparison.Ordinal));
        var migrador = db.GetService<IMigrator>();
        await migrador.MigrateAsync(anterior);

        var serieId = Guid.NewGuid();
        var tomoUno = Guid.NewGuid();
        var tomoDos = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Series" ("Id", "Titulo", "Editorial")
            VALUES ({serieId}, {"Serie Heredada"}, {"Editorial Heredada"});
            INSERT INTO "Tomos" ("Id", "SerieId", "Numero", "Edicion")
            VALUES ({tomoUno}, {serieId}, 1, {"Rústica"});
            INSERT INTO "Tomos" ("Id", "SerieId", "Numero", "Edicion")
            VALUES ({tomoDos}, {serieId}, NULL, NULL);
            """);

        await migrador.MigrateAsync();

        db.ChangeTracker.Clear();
        var tomos = await db.Tomos.AsNoTracking().OrderBy(tomo => tomo.Id).ToListAsync();
        Assert.Equal(2, tomos.Count);
        Assert.All(tomos, tomo => Assert.Null(tomo.FichaBibliotecaId));
        var conNumero = Assert.Single(tomos, tomo => tomo.Id == tomoUno);
        Assert.Equal(1, conNumero.NumeroHeredado);
        Assert.Equal("Rústica", conNumero.EdicionHeredada);
        var sinNumero = Assert.Single(tomos, tomo => tomo.Id == tomoDos);
        Assert.Null(sinNumero.NumeroHeredado);
        Assert.Null(sinNumero.EdicionHeredada);
        Assert.Empty(await db.Cuarentena.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task La_migracion_de_codigo_en_cuarentena_conserva_las_filas_existentes()
    {
        var ruta = RutaNueva();
        await using var db = new ComictecaDbContext(Opciones(ruta));
        var anterior = db.Database.GetMigrations()
            .Single(migracion => migracion.EndsWith("_BibliotecaYCuarentena", StringComparison.Ordinal));
        var migrador = db.GetService<IMigrator>();
        await migrador.MigrateAsync(anterior);

        var filaId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Cuarentena" ("Id", "Serie", "Editorial", "Numero", "Edicion")
            VALUES ({filaId}, {"Serie Cuarentena"}, {"Editorial Cuarentena"}, 3, {"Rústica"});
            """);

        await migrador.MigrateAsync();

        db.ChangeTracker.Clear();
        var fila = await db.Cuarentena.AsNoTracking().SingleAsync(actual => actual.Id == filaId);
        Assert.Equal("Serie Cuarentena", fila.Serie);
        Assert.Equal("Editorial Cuarentena", fila.Editorial);
        Assert.Equal(3, fila.Numero);
        Assert.Equal("Rústica", fila.Edicion);
        Assert.Null(fila.Codigo);
    }

    [Fact]
    public void El_modelo_no_tiene_cambios_pendientes_en_SQLite_ni_en_SQLServer()
    {
        using var sqlite = new ComictecaDbContext(Opciones(RutaNueva()));
        Assert.False(sqlite.Database.HasPendingModelChanges());

        using var sqlServer = new SqlServerDesignTimeFactory().CreateDbContext([]);
        Assert.False(sqlServer.Database.HasPendingModelChanges());
    }

    [Fact]
    public void El_script_de_migraciones_SQLServer_contiene_Biblioteca_sin_migracion_destructiva()
    {
        using var db = new SqlServerDesignTimeFactory().CreateDbContext([]);
        var script = db.GetService<IMigrator>().GenerateScript();

        Assert.Contains("CREATE TABLE [Cuarentena]", script, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE [Cuarentena] ADD [Codigo]", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [FichasBiblioteca]", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [AsociacionesCuenta]", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [FuentesCatalogo]", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [MapeosExternos]", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [CorreccionesLocales]", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [EjecucionesSincronizacion]", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [ConflictosSincronizacion]", script, StringComparison.Ordinal);
        Assert.Contains("FK_MapeosExternos_FichasBiblioteca_FichaBibliotecaId", script, StringComparison.Ordinal);
        Assert.Contains("FK_CorreccionesLocales_FichasBiblioteca_FichaBibliotecaId", script, StringComparison.Ordinal);
        Assert.Contains("FK_ConflictosSincronizacion_FichasBiblioteca_FichaBibliotecaId", script, StringComparison.Ordinal);
        Assert.Contains("IX_FuentesCatalogo_Alias", script, StringComparison.Ordinal);
        Assert.Contains("IX_MapeosExternos_AliasFuente_IdentificadorExterno", script, StringComparison.Ordinal);
        Assert.Contains("IX_CorreccionesLocales_FichaBibliotecaId", script, StringComparison.Ordinal);
        Assert.Contains("FK_AsociacionesCuenta_FichasBiblioteca_FichaBibliotecaId", script, StringComparison.Ordinal);
        Assert.Contains("IX_AsociacionesCuenta_CuentaId_FichaBibliotecaId", script, StringComparison.Ordinal);
        Assert.Contains("INSERT INTO [AsociacionesCuenta]", script, StringComparison.Ordinal);
        Assert.Contains("'cuenta-migrada'", script, StringComparison.Ordinal);
        Assert.Contains("FROM [Tomos]", script, StringComparison.Ordinal);
        Assert.Contains("WHERE [FichaBibliotecaId] IS NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("GROUP BY [FichaBibliotecaId]", script, StringComparison.Ordinal);
        Assert.Contains("FK_Tomos_FichasBiblioteca_FichaBibliotecaId", script, StringComparison.Ordinal);
        Assert.Contains("NumeroHeredado", script, StringComparison.Ordinal);
        Assert.Contains("EdicionHeredada", script, StringComparison.Ordinal);
        Assert.Contains("IX_Tomos_Codigo", script, StringComparison.Ordinal);
        Assert.Contains("WHERE [Codigo] IS NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("IX_Tomos_FichaBibliotecaId", script, StringComparison.Ordinal);
        Assert.Contains("WHERE [FichaBibliotecaId] IS NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains("IX_FichasBiblioteca_CodigoEan", script, StringComparison.Ordinal);
        Assert.Contains("WHERE [CodigoEan] IS NOT NULL", script, StringComparison.Ordinal);
        Assert.Contains(
            "IX_FichasBiblioteca_ObraId_EditorialNormalizada_NumeroNormalizado_EdicionNormalizada",
            script,
            StringComparison.Ordinal);
        Assert.DoesNotContain("INSERT INTO [Cuarentena]", script, StringComparison.Ordinal);
        Assert.DoesNotContain("DELETE FROM [Tomos]", script, StringComparison.Ordinal);
    }

    private async Task<ComictecaDbContext> CrearContextoMigradoAsync(string? ruta = null, string? hasta = null)
    {
        var db = new ComictecaDbContext(Opciones(ruta ?? RutaNueva()));
        if (hasta is null)
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.GetService<IMigrator>().MigrateAsync(hasta);
        }

        return db;
    }

    private static async Task<(FichaBiblioteca, FichaBiblioteca)> CrearFichasAsync(
        ComictecaDbContext db,
        int numeroUno,
        int numeroDos = 2)
    {
        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), $"Colección {Guid.NewGuid():N}");
        var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, $"Obra {Guid.NewGuid():N}");
        var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial Z", numeroUno, null);
        var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obra.Id, "Editorial Z", numeroDos, null);
        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
        await db.SaveChangesAsync();
        return (fichaUno, fichaDos);
    }

    private string RutaNueva() => Path.Combine(_carpeta, $"{Guid.NewGuid():N}.db");

    private static DbContextOptions<ComictecaDbContext> Opciones(string ruta) =>
        new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={ruta}")
            .Options;

    private static async Task<HashSet<string>> ConsultarNombresAsync(ComictecaDbContext db, string sql)
    {
        var nombres = new HashSet<string>(StringComparer.Ordinal);
        await using var conexion = new SqliteConnection(db.Database.GetDbConnection().ConnectionString);
        await conexion.OpenAsync();
        await using var orden = conexion.CreateCommand();
        orden.CommandText = sql;
        await using var lector = await orden.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            nombres.Add(lector.GetString(0));
        }

        return nombres;
    }

    private static async Task<Dictionary<string, ColumnaSqlite>> ConsultarColumnasAsync(ComictecaDbContext db, string tabla)
    {
        var columnas = new Dictionary<string, ColumnaSqlite>(StringComparer.Ordinal);
        await using var conexion = new SqliteConnection(db.Database.GetDbConnection().ConnectionString);
        await conexion.OpenAsync();
        await using var orden = conexion.CreateCommand();
        orden.CommandText = $"PRAGMA table_info(\"{tabla}\")";
        await using var lector = await orden.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            columnas[lector.GetString(1)] = new ColumnaSqlite(lector.GetInt64(3) == 1);
        }

        return columnas;
    }

    private static async Task<List<ClaveAjenaSqlite>> ConsultarClavesAjenasAsync(ComictecaDbContext db, string tabla)
    {
        var claves = new List<ClaveAjenaSqlite>();
        await using var conexion = new SqliteConnection(db.Database.GetDbConnection().ConnectionString);
        await conexion.OpenAsync();
        await using var orden = conexion.CreateCommand();
        orden.CommandText = $"PRAGMA foreign_key_list(\"{tabla}\")";
        await using var lector = await orden.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            claves.Add(new ClaveAjenaSqlite(lector.GetString(2), lector.GetString(3)));
        }

        return claves;
    }

    private static async Task<Dictionary<string, IndiceSqlite>> ConsultarIndicesAsync(ComictecaDbContext db, string tabla)
    {
        var indices = new Dictionary<string, IndiceSqlite>(StringComparer.Ordinal);
        await using var conexion = new SqliteConnection(db.Database.GetDbConnection().ConnectionString);
        await conexion.OpenAsync();
        await using var orden = conexion.CreateCommand();
        orden.CommandText = $"PRAGMA index_list(\"{tabla}\")";
        await using var lector = await orden.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            indices[lector.GetString(1)] = new IndiceSqlite(
                lector.GetInt64(2) == 1,
                lector.GetInt64(4) == 1);
        }

        return indices;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_carpeta, recursive: true);
    }

    private sealed record ColumnaSqlite(bool NoNulo);

    private sealed record ClaveAjenaSqlite(string Tabla, string Desde);

    private sealed record IndiceSqlite(bool Unico, bool Parcial);
}
