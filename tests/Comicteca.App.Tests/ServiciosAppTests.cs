using System.Net;
using System.Text;
using System.Text.Json;
using Comicteca.App.Core;
using Comicteca.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class ServiciosAppTests
{
    private static ConfiguracionApp Configuracion() => new()
    {
        Authority = "https://login.example.test/v2.0",
        ClientId = "00000000-0000-0000-0000-000000000001",
        ApiScope = "api://comicteca-api/acceso",
        ApiBaseUrl = "https://api.example.test",
    };

    [Fact]
    public void Registra_el_cliente_la_salud_y_los_viewmodels()
    {
        var servicios = new ServiceCollection();
        servicios.AddSingleton<IAutenticacion>(new AutenticacionFalsa());
        servicios.AddSingleton<IAlmacenSeguro>(new AlmacenFalso());
        servicios.AddSingleton<ServicioSesion>();
        servicios.AddSingleton<IVersionApp, VersionFalsa>();
        servicios.AddSingleton<Microsoft.Extensions.Logging.ILogger<InicioViewModel>>(
            NullLogger<InicioViewModel>.Instance);
        servicios.AddSingleton<Microsoft.Extensions.Logging.ILogger<DiagnosticoViewModel>>(
            NullLogger<DiagnosticoViewModel>.Instance);

        servicios.AgregarComicteca(Configuracion());

        using var proveedor = servicios.BuildServiceProvider();

        Assert.NotNull(proveedor.GetRequiredService<ClienteApi>());
        Assert.NotNull(proveedor.GetRequiredService<ComprobadorDeSalud>());
        Assert.NotNull(proveedor.GetRequiredService<InicioViewModel>());
        Assert.NotNull(proveedor.GetRequiredService<ObraViewModel>());
        Assert.NotNull(proveedor.GetRequiredService<BibliotecaViewModel>());
        Assert.NotNull(proveedor.GetRequiredService<DiagnosticoViewModel>());
        Assert.Same(proveedor.GetRequiredService<TimeProvider>(), TimeProvider.System);

        // Una sola instancia para todas las pantallas: si cada ViewModel creara
        // la suya, cerrar sesión en una dejaría a la otra con la cuenta puesta.
        Assert.Same(proveedor.GetRequiredService<SesionPagina>(), proveedor.GetRequiredService<SesionPagina>());
    }

    [Fact]
    public void No_duplica_el_reloj_si_ya_estaba_registrado()
    {
        var reloj = new RelojFalso(DateTimeOffset.UtcNow);
        var servicios = new ServiceCollection();
        servicios.AddSingleton<TimeProvider>(reloj);
        servicios.AddSingleton<IAutenticacion>(new AutenticacionFalsa());
        servicios.AddSingleton<IAlmacenSeguro>(new AlmacenFalso());
        servicios.AddSingleton<ServicioSesion>();

        servicios.AgregarComicteca(Configuracion());

        using var proveedor = servicios.BuildServiceProvider();
        Assert.Same(reloj, proveedor.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public async Task Un_post_no_se_reintenta_ante_un_fallo_de_red()
    {
        var handler = new HandlerContador(fallarPorRed: true);
        using var proveedor = Construir(handler);
        var api = proveedor.GetRequiredService<ClienteApi>();

        await Assert.ThrowsAnyAsync<ErrorApiException>(() =>
            api.CrearFichaBibliotecaAsync(
                new PeticionFichaBiblioteca("Bleach", "Bleach", "Glénat", 1, null, null)));

        Assert.Equal(1, handler.Llamadas);
    }

    [Fact]
    public async Task Una_lectura_se_reintenta_ante_un_5xx()
    {
        var handler = new HandlerContador(fallarPorRed: false);
        using var proveedor = Construir(handler);
        var api = proveedor.GetRequiredService<ClienteApi>();

        await Assert.ThrowsAnyAsync<Exception>(() => api.ListarMiColeccionAsync());

        // La tubería admite dos reintentos: la petición se intenta tres veces.
        Assert.Equal(3, handler.Llamadas);
    }

    [Fact]
    public async Task Un_put_de_estado_no_se_reintenta_ante_un_5xx()
    {
        var handler = new HandlerContador(fallarPorRed: false);
        using var proveedor = Construir(handler);
        var api = proveedor.GetRequiredService<ClienteApi>();

        await Assert.ThrowsAnyAsync<ErrorApiException>(() =>
            api.GuardarEstadoCuentaAsync(Guid.NewGuid(), true, false));

        Assert.Equal(1, handler.Llamadas);
    }

    [Fact]
    public async Task Un_put_no_se_reintenta_ante_un_5xx()
    {
        var handler = new HandlerContador(fallarPorRed: false);
        using var proveedor = Construir(handler);
        var api = proveedor.GetRequiredService<ClienteApi>();

        await Assert.ThrowsAnyAsync<ErrorApiException>(() =>
            api.ActualizarFichaBibliotecaAsync(
                Guid.NewGuid(),
                new PeticionFichaBiblioteca("Bleach", "Bleach", "Glénat", 1, null, null)));

        Assert.Equal(1, handler.Llamadas);
    }

    [Fact]
    public async Task Un_delete_no_se_reintenta_ante_un_5xx()
    {
        var handler = new HandlerContador(fallarPorRed: false);
        using var proveedor = Construir(handler);
        var api = proveedor.GetRequiredService<ClienteApi>();

        await Assert.ThrowsAnyAsync<ErrorApiException>(() =>
            api.BorrarFichaBibliotecaAsync(Guid.NewGuid()));

        Assert.Equal(1, handler.Llamadas);
    }

    [Fact]
    public async Task Las_cancelaciones_no_abren_el_cortocircuito()
    {
        var handler = new HandlerCancelable();
        using var proveedor = Construir(handler);
        var api = proveedor.GetRequiredService<ClienteApi>();

        handler.Cancelar = true;
        for (var i = 0; i < 10; i++)
        {
            handler.PrepararCancelacion();
            using var cancelacion = new CancellationTokenSource();
            var tarea = api.ListarMiColeccionAsync(ct: cancelacion.Token);
            await handler.Entrada.WaitAsync(TimeSpan.FromSeconds(5));
            cancelacion.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tarea);
        }

        handler.Cancelar = false;
        var pagina = await api.ListarMiColeccionAsync();

        Assert.Empty(pagina.Grupos);
        Assert.Equal(1, handler.Exitosas);
    }

    [Fact]
    public async Task Los_4xx_esperados_no_abren_el_cortocircuito()
    {
        var handler = new HandlerCancelable { Estado = HttpStatusCode.NotFound };
        using var proveedor = Construir(handler);
        var api = proveedor.GetRequiredService<ClienteApi>();

        for (var i = 0; i < 10; i++)
        {
            await Assert.ThrowsAsync<ErrorApiException>(() => api.ListarMiColeccionAsync());
        }

        handler.Estado = HttpStatusCode.OK;
        var pagina = await api.ListarMiColeccionAsync();

        Assert.Empty(pagina.Grupos);
        Assert.Equal(10, handler.Fallidas);
        Assert.Equal(1, handler.Exitosas);
    }

    private static ServiceProvider Construir(HttpMessageHandler handler)
    {
        var servicios = new ServiceCollection();
        servicios.AddSingleton<IAutenticacion>(new AutenticacionFalsa());
        servicios.AddSingleton<IAlmacenSeguro>(new AlmacenFalso());
        servicios.AddSingleton<ServicioSesion>();
        servicios.AddSingleton<IVersionApp, VersionFalsa>();
        servicios.AddSingleton<Microsoft.Extensions.Logging.ILogger<InicioViewModel>>(
            NullLogger<InicioViewModel>.Instance);
        servicios.AddSingleton<Microsoft.Extensions.Logging.ILogger<DiagnosticoViewModel>>(
            NullLogger<DiagnosticoViewModel>.Instance);

        servicios.AgregarComicteca(Configuracion());
        servicios.AddHttpClient<ClienteApi>()
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        return servicios.BuildServiceProvider();
    }

    private sealed class HandlerCancelable : HttpMessageHandler
    {
        private TaskCompletionSource _entrada = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Cancelar { get; set; }

        public HttpStatusCode Estado { get; set; } = HttpStatusCode.OK;

        public int Llamadas { get; private set; }

        public int Exitosas { get; private set; }

        public int Fallidas { get; private set; }

        public Task Entrada => _entrada.Task;

        public void PrepararCancelacion()
        {
            _entrada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Llamadas++;

            if (Cancelar)
            {
                _entrada.TrySetResult();
                var espera = new TaskCompletionSource<HttpResponseMessage>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                using (cancellationToken.Register(() => espera.TrySetCanceled(cancellationToken)))
                {
                    return await espera.Task;
                }
            }

            if (Estado != HttpStatusCode.OK)
            {
                Fallidas++;
                return new HttpResponseMessage(Estado) { RequestMessage = request };
            }

            Exitosas++;
            var json = JsonSerializer.Serialize(
                PaginaDeMiColeccionDto.Vacia,
                ContextoJson.Default.PaginaDeMiColeccionDto);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class HandlerContador(bool fallarPorRed) : HttpMessageHandler
    {
        public int Llamadas { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Llamadas++;

            if (fallarPorRed)
            {
                throw new HttpRequestException("sin red");
            }

            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
            {
                RequestMessage = request,
            });
        }
    }
}
