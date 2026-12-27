using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

/// <summary>
/// Presupuesto de las operaciones que comprueban y guardan: una sola conexión,
/// una transacción explícita y el cierre correcto en éxito, conflicto y fallo.
/// </summary>
public sealed class TransaccionesEnUnaConexionTests : IDisposable
{
    private const string EanUno = "9780306406157";
    private const string EanDos = "4006381333931";

    private readonly string _carpeta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-transacciones-{Guid.NewGuid():N}");

    public TransaccionesEnUnaConexionTests() => Directory.CreateDirectory(_carpeta);

    [Fact]
    public async Task Importar_crear_actualizar_y_borrar_usan_una_conexion_y_una_transaccion()
    {
        var ruta = RutaNueva();
        await using (var preparar = await CrearBaseAsync(ruta))
        {
            Assert.NotNull(preparar);
        }

        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        var transacciones = new ContadorDeTransacciones();

        const string csv = """
            Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan
            Colección A,Obra A,Editorial X,1,Rústica,9780306406157
            """;

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var importada = await new EfMantenimientoBiblioteca(db).ImportarCsvAsync(csv);
            Assert.True(importada.Importada);
            ExigirComprometida("importación CSV", conexiones, comandos, transacciones, 4);
        }

        Guid fichaId;
        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var creada = await new EfMantenimientoBiblioteca(db).CrearFichaAsync(
                new EntradaFichaBiblioteca("Colección B", "Obra B", "Editorial Y", 1, "Cartoné", EanDos));
            Assert.Equal(EstadoFichaBiblioteca.Guardada, creada.Estado);
            fichaId = creada.Ficha!.Id;
            ExigirComprometida("alta de ficha", conexiones, comandos, transacciones, 4);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var actualizada = await new EfMantenimientoBiblioteca(db).ActualizarFichaAsync(
                fichaId,
                new EntradaFichaBiblioteca("Colección B", "Obra B", "Editorial Y", 1, "Deluxe", EanDos));
            Assert.Equal(EstadoFichaBiblioteca.Guardada, actualizada.Estado);
            ExigirComprometida("edición de ficha", conexiones, comandos, transacciones, 4);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var borrada = await new EfMantenimientoBiblioteca(db).BorrarFichaAsync(fichaId);
            Assert.Equal(EstadoBorradoFicha.Borrada, borrada);
            ExigirComprometida("baja de ficha", conexiones, comandos, transacciones, 4);
        }
    }

    [Fact]
    public async Task Conciliar_importar_y_agregar_tomo_de_ficha_confirman_una_transaccion()
    {
        var ruta = RutaNueva();
        Guid fichaId;
        await using (var db = await CrearBaseAsync(ruta))
        {
            fichaId = await SembrarFichaAsync(db, enlazada: false);
        }

        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        var transacciones = new ContadorDeTransacciones();

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var conciliacion = await new EfConciliacionColeccion(db).ConciliarAsync([]);
            Assert.True(conciliacion.Aplicada);
            ExigirComprometida("conciliación", conexiones, comandos, transacciones, 4);
        }

        const string csv = """
            Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan
            Colección C,Obra C,Editorial Z,1,Rústica,4006381333931
            """;

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var importada = await new EfMantenimientoBiblioteca(db).ImportarCsvAsync(csv);
            Assert.True(importada.Importada);
            ExigirComprometida("importación CSV", conexiones, comandos, transacciones, 4);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var alta = await new EfSerieWriter(db).AgregarTomoDeFichaAsync(fichaId);
            Assert.Equal(EstadoAltaTomo.Creado, alta.Estado);
            ExigirComprometida("alta de tomo desde ficha", conexiones, comandos, transacciones, 4);
        }
    }

    [Fact]
    public async Task Los_rechazos_y_conflictos_revierten_la_transaccion_sin_segunda_conexion()
    {
        var ruta = RutaNueva();
        Guid fichaId;
        await using (var db = await CrearBaseAsync(ruta))
        {
            fichaId = await SembrarFichaAsync(db, enlazada: true);
        }

        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        var transacciones = new ContadorDeTransacciones();

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var importada = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial X", "2", "Rústica", EanDos),
                new FilaImportacionBiblioteca(3, "Colección A", "Obra B", "Editorial X", "1", "Rústica", EanDos),
            ]);
            Assert.False(importada.Importada);
            ExigirRevertida("importación con duplicado", conexiones, comandos, transacciones, 4);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var importada = await new EfMantenimientoBiblioteca(db).ImportarCsvAsync("Otra,Cosa\nX,Y\n");
            Assert.False(importada.Importada);
            ExigirSinConexion("CSV mal formado", conexiones, comandos, transacciones);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var creada = await new EfMantenimientoBiblioteca(db).CrearFichaAsync(
                new EntradaFichaBiblioteca("Colección A", "Obra A", "Editorial X", 1, "Rústica", EanUno));
            Assert.Equal(EstadoFichaBiblioteca.Conflicto, creada.Estado);
            ExigirRevertida("alta de ficha con EAN duplicado", conexiones, comandos, transacciones, 3);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var actualizada = await new EfMantenimientoBiblioteca(db).ActualizarFichaAsync(
                Guid.NewGuid(),
                new EntradaFichaBiblioteca("Colección A", "Obra A", "Editorial X", 1, "Rústica", EanUno));
            Assert.Equal(EstadoFichaBiblioteca.NoEncontrada, actualizada.Estado);
            ExigirRevertida("edición de ficha inexistente", conexiones, comandos, transacciones, 1);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var borrada = await new EfMantenimientoBiblioteca(db).BorrarFichaAsync(Guid.NewGuid());
            Assert.Equal(EstadoBorradoFicha.NoEncontrada, borrada);
            ExigirRevertida("baja de ficha inexistente", conexiones, comandos, transacciones, 1);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var borrada = await new EfMantenimientoBiblioteca(db).BorrarFichaAsync(fichaId);
            Assert.Equal(EstadoBorradoFicha.EnUso, borrada);
            ExigirRevertida("baja de ficha en uso", conexiones, comandos, transacciones, 2);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var conciliacion = await new EfConciliacionColeccion(db).ConciliarAsync(
            [
                new FilaConciliacion(2, " ", "Editorial X", "1", "Rústica", null),
            ]);
            Assert.False(conciliacion.Aplicada);
            ExigirSinConexion("conciliación inválida", conexiones, comandos, transacciones);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var alta = await new EfSerieWriter(db).AgregarTomoDeFichaAsync(Guid.NewGuid());
            Assert.Equal(EstadoAltaTomo.NoEncontrado, alta.Estado);
            ExigirRevertida("tomo desde ficha inexistente", conexiones, comandos, transacciones, 1);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var alta = await new EfSerieWriter(db).AgregarTomoDeFichaAsync(fichaId);
            Assert.Equal(EstadoAltaTomo.FichaDuplicada, alta.Estado);
            ExigirRevertida("tomo desde ficha ya enlazada", conexiones, comandos, transacciones, 2);
        }
    }

    [Fact]
    public async Task Recuperar_tomos_heredados_usa_una_conexion_y_confirma_la_transaccion()
    {
        var ruta = RutaNueva();
        await using (var db = await CrearBaseAsync(ruta))
        {
            var serie = new Serie(Guid.NewGuid(), "Serie heredada", "Editorial X");
            db.Series.Add(serie);
            await db.SaveChangesAsync();
            var tomoId = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Tomos" ("Id", "SerieId", "FichaBibliotecaId", "NumeroHeredado", "EdicionHeredada", "Codigo")
                VALUES ({tomoId}, {serie.Id}, NULL, {1}, {"Rústica"}, {EanUno});
                """);
        }

        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        var transacciones = new ContadorDeTransacciones();

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            Assert.Equal(1, await RecuperacionDeColeccionHeredada.RecuperarAsync(db));
            ExigirComprometida("recuperación de tomos heredados", conexiones, comandos, transacciones, 5);
        }

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            Assert.Equal(0, await RecuperacionDeColeccionHeredada.RecuperarAsync(db));
            ExigirRevertida("recuperación sin pendientes", conexiones, comandos, transacciones, 1);
        }
    }

    [Fact]
    public async Task Un_fallo_al_guardar_revierte_la_importacion_y_cierra_la_conexion()
    {
        var ruta = RutaNueva();
        await using (var db = await CrearBaseAsync(ruta))
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER fallo_transaccion BEFORE INSERT ON FichasBiblioteca
                WHEN NEW.Editorial = 'Fallar'
                BEGIN
                    SELECT RAISE(ABORT, 'fallo de prueba');
                END;
                """);
        }

        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        var transacciones = new ContadorDeTransacciones();

        await using (var db = Abrir(ruta, conexiones, comandos, transacciones))
        {
            Reiniciar(conexiones, comandos, transacciones);
            var resultado = await new EfMantenimientoBiblioteca(db).ImportarAsync(
            [
                new FilaImportacionBiblioteca(2, "Colección A", "Obra A", "Editorial Buena", "1", "Rústica", EanUno),
                new FilaImportacionBiblioteca(3, "Colección A", "Obra B", "Fallar", "1", "Rústica", EanDos),
            ]);
            Assert.False(resultado.Importada);
            ExigirRevertida("fallo de base al guardar", conexiones, comandos, transacciones, 4);
        }

        await using var comprobacion = await AbrirSinInterceptoresAsync(ruta);
        Assert.Equal(0, await comprobacion.ColeccionesBiblioteca.CountAsync());
        Assert.Equal(0, await comprobacion.ObrasBiblioteca.CountAsync());
        Assert.Equal(0, await comprobacion.FichasBiblioteca.CountAsync());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_carpeta, recursive: true);
    }

    private static void Reiniciar(
        ContadorDeConexiones conexiones,
        ContadorDeComandos comandos,
        ContadorDeTransacciones transacciones)
    {
        conexiones.Reiniciar();
        comandos.Reiniciar();
        transacciones.Reiniciar();
    }

    private static void ExigirComprometida(
        string caso,
        ContadorDeConexiones conexiones,
        ContadorDeComandos comandos,
        ContadorDeTransacciones transacciones,
        int minimoComandos)
    {
        ExigirConexionUnica(caso, conexiones, comandos, minimoComandos);
        Assert.Equal(1, transacciones.Iniciadas);
        Assert.Equal(1, transacciones.Confirmadas);
        Assert.Equal(0, transacciones.Revertidas);
    }

    private static void ExigirRevertida(
        string caso,
        ContadorDeConexiones conexiones,
        ContadorDeComandos comandos,
        ContadorDeTransacciones transacciones,
        int minimoComandos)
    {
        ExigirConexionUnica(caso, conexiones, comandos, minimoComandos);
        Assert.Equal(1, transacciones.Iniciadas);
        Assert.Equal(0, transacciones.Confirmadas);
        Assert.Equal(1, transacciones.Revertidas);
    }

    private static void ExigirConexionUnica(
        string caso,
        ContadorDeConexiones conexiones,
        ContadorDeComandos comandos,
        int minimoComandos)
    {
        Assert.True(
            conexiones.Abiertas == 1 && conexiones.Cerradas == 1,
            $"{caso}: se esperaba una conexión abierta y cerrada y hubo {conexiones.Abiertas}/{conexiones.Cerradas}.");
        Assert.True(
            comandos.Comandos >= minimoComandos,
            $"{caso}: se esperaban al menos {minimoComandos} comandos y hubo {comandos.Comandos}.");
    }

    private static void ExigirSinConexion(
        string caso,
        ContadorDeConexiones conexiones,
        ContadorDeComandos comandos,
        ContadorDeTransacciones transacciones)
    {
        Assert.True(
            conexiones.Abiertas == 0 && conexiones.Cerradas == 0,
            $"{caso}: la validación no debía abrir conexión y hubo {conexiones.Abiertas}/{conexiones.Cerradas}.");
        Assert.True(
            comandos.Comandos == 0,
            $"{caso}: la validación no debía ejecutar comandos y hubo {comandos.Comandos}.");
        Assert.Equal(0, transacciones.Iniciadas);
        Assert.Equal(0, transacciones.Confirmadas);
        Assert.Equal(0, transacciones.Revertidas);
    }

    private string RutaNueva() => Path.Combine(_carpeta, $"{Guid.NewGuid():N}.db");

    private static async Task<ComictecaDbContext> CrearBaseAsync(string ruta)
    {
        var db = await AbrirSinInterceptoresAsync(ruta);
        await db.Database.MigrateAsync();
        return db;
    }

    private static ComictecaDbContext Abrir(
        string ruta,
        ContadorDeConexiones conexiones,
        ContadorDeComandos comandos,
        ContadorDeTransacciones transacciones)
    {
        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={ruta};Pooling=False")
            .AddInterceptors(conexiones, comandos, transacciones)
            .Options;
        return new ComictecaDbContext(opciones);
    }

    private static Task<ComictecaDbContext> AbrirSinInterceptoresAsync(string ruta)
    {
        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={ruta};Pooling=False")
            .Options;
        return Task.FromResult(new ComictecaDbContext(opciones));
    }

    private static async Task<Guid> SembrarFichaAsync(ComictecaDbContext db, bool enlazada)
    {
        var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección A");
        var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra A");
        var ficha = new FichaBiblioteca(
            Guid.NewGuid(),
            obra.Id,
            "Editorial X",
            1,
            "Rústica",
            new CodigoEan(EanUno));
        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.Add(ficha);

        if (enlazada)
        {
            var serie = new Serie(Guid.NewGuid(), "Serie A", "Editorial X");
            serie.AgregarTomo(ficha.Id, new CodigoEan(EanUno));
            db.Series.Add(serie);
        }

        await db.SaveChangesAsync();
        return ficha.Id;
    }
}
