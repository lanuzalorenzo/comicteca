using System.Data.Common;
using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Comicteca.Tests;

/// <summary>
/// Con la agrupación desactivada (ADR 0003), una lectura que hace varias consultas
/// debe abrir una sola conexión y cerrarla al terminar; las de una sola consulta
/// también abren y cierran exactamente una.
/// </summary>
public sealed class LecturaEnUnaConexionTests : IDisposable
{
    private const string Codigo = "9780306406157";
    private const string CodigoInexistente = "9783161484100";
    private const string CuentaDeConexion = "cuenta-conexion";

    private readonly string _ruta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-conexion-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Las_lecturas_de_varias_consultas_comparten_una_conexion_y_la_cierran()
    {
        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        await using var db = await CrearBaseAsync(conexiones, comandos);

        var series = new EfSerieReader(db);
        var biblioteca = new EfBibliotecaReader(db);
        var miColeccion = new EfMiColeccionReader(db);
        var fuentes = new EfFuentesAdminReader(db, new ConfiguracionFuentes([]));
        var fichaId = await db.FichasBiblioteca.AsNoTracking()
            .Select(ficha => ficha.Id)
            .SingleAsync();

        void ExigirPresupuesto(string caso)
        {
            Assert.True(
                conexiones.Abiertas == 1 && conexiones.Cerradas == 1,
                $"{caso}: se esperaba una conexión abierta y cerrada y hubo {conexiones.Abiertas}/{conexiones.Cerradas}.");
            Assert.True(
                comandos.Comandos >= 2,
                $"{caso}: se esperaban varias consultas sobre la conexión compartida y hubo {comandos.Comandos}.");
        }

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var listado = await series.ListarAsync(ConsultaDeSeries.Crear());
        Assert.Single(listado.Series);
        ExigirPresupuesto("listado");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var detalle = await series.ObtenerAsync(listado.Series[0].Id);
        Assert.NotNull(detalle);
        ExigirPresupuesto("detalle");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var porCodigo = await series.ObtenerPorCodigoAsync(Codigo);
        Assert.NotNull(porCodigo);
        ExigirPresupuesto("búsqueda por código");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var pagina = await biblioteca.BuscarAsync(ConsultaDeBiblioteca.Crear());
        Assert.Single(pagina.Fichas);
        ExigirPresupuesto("búsqueda de Biblioteca");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var codigoConFiltroVacio = await biblioteca.BuscarConExistenciaAsync(
            ConsultaDeBiblioteca.Crear(codigo: Codigo, titulo: "No coincide"));
        Assert.Empty(codigoConFiltroVacio.Pagina.Fichas);
        Assert.True(codigoConFiltroVacio.ExisteCodigo);
        ExigirPresupuesto("código existente con filtro vacío");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var codigoInexistente = await biblioteca.BuscarConExistenciaAsync(
            ConsultaDeBiblioteca.Crear(codigo: CodigoInexistente));
        Assert.Empty(codigoInexistente.Pagina.Fichas);
        Assert.False(codigoInexistente.ExisteCodigo);
        ExigirPresupuesto("código inexistente");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var coleccion = await miColeccion.ListarAsync(
            CuentaDeConexion,
            ConsultaMiColeccion.Crear());
        Assert.Single(coleccion.Grupos);
        ExigirPresupuesto("Mi colección");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var obra = await miColeccion.ObtenerObraAsync(
            CuentaDeConexion,
            coleccion.Grupos[0].ObraId,
            coleccion.Grupos[0].Editorial);
        Assert.NotNull(obra);
        Assert.Single(obra.Fichas);
        ExigirPresupuesto("detalle de obra de Mi colección");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var procedencia = await fuentes.ObtenerProcedenciaAsync(fichaId);
        Assert.NotNull(procedencia);
        ExigirPresupuesto("procedencia de ficha");
    }

    [Fact]
    public async Task Las_lecturas_de_una_sola_consulta_abren_y_cierran_una_conexion()
    {
        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        await using var db = await CrearBaseAsync(conexiones, comandos);
        var fichaId = await db.FichasBiblioteca.AsNoTracking().Select(ficha => ficha.Id).SingleAsync();

        void ExigirUna(string caso)
        {
            Assert.True(
                conexiones.Abiertas == 1 && conexiones.Cerradas == 1,
                $"{caso}: se esperaba una conexión abierta y cerrada y hubo {conexiones.Abiertas}/{conexiones.Cerradas}.");
            Assert.True(
                comandos.Comandos == 1,
                $"{caso}: se esperaba una sola consulta y hubo {comandos.Comandos}.");
        }

        var biblioteca = new EfBibliotecaReader(db);

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var ficha = await biblioteca.ObtenerAsync(fichaId);
        Assert.NotNull(ficha);
        ExigirUna("ficha de Biblioteca");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        var inexistente = await biblioteca.ObtenerAsync(Guid.NewGuid());
        Assert.Null(inexistente);
        ExigirUna("ficha de Biblioteca inexistente");

        var cuarentena = new EfCuarentenaReader(db);
        conexiones.Reiniciar();
        comandos.Reiniciar();
        var filas = await cuarentena.ListarAsync();
        Assert.Single(filas);
        ExigirUna("cuarentena");

        var auditoria = new EfAuditoriaReader(db);
        conexiones.Reiniciar();
        comandos.Reiniciar();
        var registros = await auditoria.ListarAsync(10);
        Assert.NotEmpty(registros);
        ExigirUna("auditoría");

        var fuentes = new EfFuentesAdminReader(db, new ConfiguracionFuentes([]));
        conexiones.Reiniciar();
        comandos.Reiniciar();
        Assert.Empty(await fuentes.ListarFuentesAsync());
        ExigirUna("fuentes");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        Assert.Empty(await fuentes.ListarEjecucionesAsync(null, 20));
        ExigirUna("ejecuciones de sincronización");

        conexiones.Reiniciar();
        comandos.Reiniciar();
        Assert.Empty(await fuentes.ListarConflictosAsync(null));
        ExigirUna("conflictos de sincronización");
    }

    [Fact]
    public async Task La_conexion_se_cierra_si_la_lectura_falla()
    {
        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        await using var db = await CrearBaseAsync(conexiones, comandos, new InterceptorQueFalla());
        var series = new EfSerieReader(db);

        conexiones.Reiniciar();
        comandos.Reiniciar();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => series.ListarAsync(ConsultaDeSeries.Crear()));
        Assert.Equal(1, conexiones.Abiertas);
        Assert.Equal(1, conexiones.Cerradas);
    }

    [Fact]
    public async Task La_conexion_se_cierra_si_la_lectura_se_cancela()
    {
        var conexiones = new ContadorDeConexiones();
        var comandos = new ContadorDeComandos();
        using var cancelacion = new CancellationTokenSource();
        await using var db = await CrearBaseAsync(
            conexiones,
            comandos,
            new InterceptorQueCancela(cancelacion));
        var series = new EfSerieReader(db);

        conexiones.Reiniciar();
        comandos.Reiniciar();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => series.ListarAsync(ConsultaDeSeries.Crear(), cancelacion.Token));
        Assert.Equal(1, conexiones.Abiertas);
        Assert.Equal(1, conexiones.Cerradas);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_ruta))
        {
            File.Delete(_ruta);
        }
    }

    private async Task<ComictecaDbContext> CrearBaseAsync(
        ContadorDeConexiones conexiones,
        ContadorDeComandos comandos,
        params DbCommandInterceptor[] interceptores)
    {
        var cadena = $"Data Source={_ruta};Pooling=False";
        var opcionesSinInterceptores = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite(cadena)
            .Options;

        await using (var preparar = new ComictecaDbContext(opcionesSinInterceptores))
        {
            await preparar.Database.MigrateAsync();

            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Conexión");
            var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Conexión");
            var ficha = new FichaBiblioteca(
                Guid.NewGuid(),
                obra.Id,
                "Editorial Conexión",
                1,
                "Rústica",
                new CodigoEan(Codigo));
            var serie = new Serie(Guid.NewGuid(), "Serie Conexión", "Editorial Conexión");
            serie.AgregarTomo(ficha.Id, new CodigoEan(Codigo));
            preparar.ColeccionesBiblioteca.Add(coleccion);
            preparar.ObrasBiblioteca.Add(obra);
            preparar.FichasBiblioteca.Add(ficha);
            preparar.AsociacionesCuenta.Add(new AsociacionCuenta(
                Guid.NewGuid(), CuentaDeConexion, ficha.Id, tengo: true, leido: false));
            preparar.Series.Add(serie);
            preparar.Cuarentena.Add(new FilaEnCuarentena(
                Guid.NewGuid(),
                "Serie Cuarentena",
                "Editorial Conexión",
                2,
                "Cartoné",
                new CodigoEan(CodigoInexistente)));
            preparar.RegistrosDeAuditoria.Add(Auditoria.AltaDeSerie(serie, "cuenta-conexion"));
            await preparar.SaveChangesAsync();
        }

        var constructor = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite(cadena)
            .AddInterceptors(conexiones, comandos);
        foreach (var interceptor in interceptores)
        {
            constructor.AddInterceptors(interceptor);
        }

        return new ComictecaDbContext(constructor.Options);
    }

    private sealed class InterceptorQueFalla : DbCommandInterceptor
    {
        private int _comandos;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (++_comandos == 2)
            {
                throw new InvalidOperationException("Fallo simulado en la segunda consulta.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class InterceptorQueCancela(CancellationTokenSource cancelacion) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            cancelacion.Cancel();
            throw new OperationCanceledException(cancelacion.Token);
        }
    }
}
