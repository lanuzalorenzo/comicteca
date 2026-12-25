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
/// debe abrir una sola conexión y cerrarla al terminar.
/// </summary>
public sealed class LecturaEnUnaConexionTests : IDisposable
{
    private const string Codigo = "9780306406157";
    private const string CodigoInexistente = "9783161484100";

    private readonly string _ruta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-conexion-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task Las_lecturas_de_varias_consultas_comparten_una_conexion_y_la_cierran()
    {
        var contador = new ContadorDeConexiones();
        await using var db = await CrearBaseAsync(contador);

        var series = new EfSerieReader(db);
        var biblioteca = new EfBibliotecaReader(db);

        contador.Reiniciar();
        var listado = await series.ListarAsync(ConsultaDeSeries.Crear());
        Assert.Single(listado.Series);
        Assert.Equal(1, contador.Abiertas);
        Assert.Equal(1, contador.Cerradas);

        contador.Reiniciar();
        var detalle = await series.ObtenerAsync(listado.Series[0].Id);
        Assert.NotNull(detalle);
        Assert.Equal(1, contador.Abiertas);
        Assert.Equal(1, contador.Cerradas);

        contador.Reiniciar();
        var porCodigo = await series.ObtenerPorCodigoAsync(Codigo);
        Assert.NotNull(porCodigo);
        Assert.Equal(1, contador.Abiertas);
        Assert.Equal(1, contador.Cerradas);

        contador.Reiniciar();
        var pagina = await biblioteca.BuscarAsync(ConsultaDeBiblioteca.Crear());
        Assert.Single(pagina.Fichas);
        Assert.Equal(1, contador.Abiertas);
        Assert.Equal(1, contador.Cerradas);

        contador.Reiniciar();
        var codigoConFiltroVacio = await biblioteca.BuscarConExistenciaAsync(
            ConsultaDeBiblioteca.Crear(codigo: Codigo, titulo: "No coincide"));
        Assert.Empty(codigoConFiltroVacio.Pagina.Fichas);
        Assert.True(codigoConFiltroVacio.ExisteCodigo);
        Assert.Equal(1, contador.Abiertas);
        Assert.Equal(1, contador.Cerradas);

        contador.Reiniciar();
        var codigoInexistente = await biblioteca.BuscarConExistenciaAsync(
            ConsultaDeBiblioteca.Crear(codigo: CodigoInexistente));
        Assert.Empty(codigoInexistente.Pagina.Fichas);
        Assert.False(codigoInexistente.ExisteCodigo);
        Assert.Equal(1, contador.Abiertas);
        Assert.Equal(1, contador.Cerradas);
    }

    [Fact]
    public async Task La_conexion_se_cierra_si_la_lectura_falla()
    {
        var contador = new ContadorDeConexiones();
        await using var db = await CrearBaseAsync(contador, new InterceptorQueFalla());
        var series = new EfSerieReader(db);

        contador.Reiniciar();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => series.ListarAsync(ConsultaDeSeries.Crear()));
        Assert.Equal(1, contador.Abiertas);
        Assert.Equal(1, contador.Cerradas);
    }

    [Fact]
    public async Task La_conexion_se_cierra_si_la_lectura_se_cancela()
    {
        var contador = new ContadorDeConexiones();
        using var cancelacion = new CancellationTokenSource();
        await using var db = await CrearBaseAsync(
            contador,
            new InterceptorQueCancela(cancelacion));
        var series = new EfSerieReader(db);

        contador.Reiniciar();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => series.ListarAsync(ConsultaDeSeries.Crear(), cancelacion.Token));
        Assert.Equal(1, contador.Abiertas);
        Assert.Equal(1, contador.Cerradas);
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
        ContadorDeConexiones contador,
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
            preparar.Series.Add(serie);
            await preparar.SaveChangesAsync();
        }

        var constructor = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite(cadena)
            .AddInterceptors(contador);
        foreach (var interceptor in interceptores)
        {
            constructor.AddInterceptors(interceptor);
        }

        return new ComictecaDbContext(constructor.Options);
    }

    private sealed class ContadorDeConexiones : DbConnectionInterceptor
    {
        private int _abiertas;
        private int _cerradas;

        public int Abiertas => Volatile.Read(ref _abiertas);

        public int Cerradas => Volatile.Read(ref _cerradas);

        public void Reiniciar()
        {
            Interlocked.Exchange(ref _abiertas, 0);
            Interlocked.Exchange(ref _cerradas, 0);
        }

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            Interlocked.Increment(ref _abiertas);
            base.ConnectionOpened(connection, eventData);
        }

        public override Task ConnectionOpenedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _abiertas);
            return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
        }

        public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData)
        {
            Interlocked.Increment(ref _cerradas);
            base.ConnectionClosed(connection, eventData);
        }

        public override Task ConnectionClosedAsync(
            DbConnection connection,
            ConnectionEndEventData eventData)
        {
            Interlocked.Increment(ref _cerradas);
            return base.ConnectionClosedAsync(connection, eventData);
        }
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
