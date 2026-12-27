using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.Timeout;

namespace Comicteca.App.Core;

/// <summary>
/// Registro del núcleo: HttpClient con SocketsHttpHandler, autorización,
/// registro y telemetría, más la resiliencia de Microsoft.Extensions.Http.
/// La aplicación Android añade SecureStorage, la clave local y la interfaz.
/// </summary>
public static class ServiciosApp
{
    private static readonly TimeSpan VidaConexion = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan TiempoConexion = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TiempoTotal = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan TiempoSalud = TimeSpan.FromSeconds(6);

    public static IServiceCollection AgregarComicteca(
        this IServiceCollection servicios,
        ConfiguracionApp configuracion)
    {
        ArgumentNullException.ThrowIfNull(servicios);
        ArgumentNullException.ThrowIfNull(configuracion);

        servicios.AddSingleton(configuracion);

        if (!servicios.Any(descriptor => descriptor.ServiceType == typeof(TimeProvider)))
        {
            servicios.AddSingleton(TimeProvider.System);
        }

        servicios.AddTransient<ManejadorDeAutorizacion>();
        servicios.AddTransient<ManejadorDeRegistro>();
        servicios.AddTransient<ManejadorDeTelemetria>();

        servicios
            .AddHttpClient<ClienteApi>(http =>
            {
                http.BaseAddress = new Uri(configuracion.ApiBaseUrlConBarra, UriKind.Absolute);
                http.Timeout = Timeout.InfiniteTimeSpan;
                http.DefaultRequestHeaders.Accept.Add(new("application/json"));
            })
            .ConfigurePrimaryHttpMessageHandler(CrearHandler)
            .AddHttpMessageHandler<ManejadorDeTelemetria>()
            .AddHttpMessageHandler<ManejadorDeAutorizacion>()
            .AddHttpMessageHandler<ManejadorDeRegistro>()
            .AddResilienceHandler("api", ConstruirResiliencia);

        servicios
            .AddHttpClient("salud", http =>
            {
                http.BaseAddress = new Uri(configuracion.ApiBaseUrlConBarra, UriKind.Absolute);
                http.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(CrearHandler)
            .AddResilienceHandler("salud", pipeline => pipeline.AddTimeout(TiempoSalud));

        servicios.AddTransient(proveedor => new ComprobadorDeSalud(
            proveedor.GetRequiredService<IHttpClientFactory>().CreateClient("salud"),
            proveedor.GetRequiredService<TimeProvider>()));

        // Una sola instancia para todas las pantallas: si cada ViewModel creara
        // la suya, cerrar sesión en una dejaría a la otra con la cuenta puesta.
        servicios.AddSingleton<SesionPagina>();

        servicios.AddTransient<InicioViewModel>();
        servicios.AddTransient<ObraViewModel>();
        servicios.AddTransient<BibliotecaViewModel>();
        servicios.AddTransient<CuarentenaViewModel>();
        servicios.AddTransient<DiagnosticoViewModel>();

        return servicios;
    }

    private static SocketsHttpHandler CrearHandler() => new()
    {
        PooledConnectionLifetime = VidaConexion,
        ConnectTimeout = TiempoConexion,
        AutomaticDecompression = DecompressionMethods.All,
        AllowAutoRedirect = false,
        UseCookies = false,
        MaxConnectionsPerServer = 4,
    };

    private static void ConstruirResiliencia(ResiliencePipelineBuilder<HttpResponseMessage> pipeline)
    {
        // El timeout es el más externo: cubre también los reintentos.
        pipeline.AddTimeout(TiempoTotal);

        pipeline.AddRetry(new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = 2,
            Delay = TimeSpan.FromMilliseconds(300),
            MaxDelay = TimeSpan.FromSeconds(3),
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            ShouldHandle = argumentos =>
            {
                // Solo se reintentan lecturas GET. Un POST, un PUT o un DELETE
                // no se repiten nunca: la respuesta puede perderse después de
                // escribir y el reintento daría un 409, un duplicado lógico o
                // un 404. Se mira antes que la excepción porque un fallo de red
                // también llega sin respuesta.
                if (argumentos.Context.GetRequestMessage()?.Method != HttpMethod.Get)
                {
                    return ValueTask.FromResult(false);
                }

                return ValueTask.FromResult(SePuedeReintentar(argumentos.Outcome));
            },
        });

        pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            MinimumThroughput = 8,
            BreakDuration = TimeSpan.FromSeconds(15),
            ShouldHandle = argumentos => ValueTask.FromResult(EsFallo(argumentos.Outcome)),
        });
    }

    /// <summary>
    /// Solo se reintenta una lectura GET: las escrituras (POST, PUT, DELETE) no
    /// se repiten porque la respuesta puede perderse después de aplicar el
    /// cambio y el reintento daría un 409, un duplicado lógico o un 404.
    /// </summary>
    private static bool SePuedeReintentar(Outcome<HttpResponseMessage> resultado)
    {
        if (resultado.Result is { RequestMessage: { Method: { } metodo } } && metodo != HttpMethod.Get)
        {
            return false;
        }

        if (resultado.Exception is HttpRequestException or TimeoutRejectedException)
        {
            return true;
        }

        if (resultado.Result is not { } respuesta)
        {
            return false;
        }

        return respuesta.StatusCode is HttpStatusCode.RequestTimeout
            or HttpStatusCode.TooManyRequests
            or >= HttpStatusCode.InternalServerError;
    }

    // Cancelar una petición (por ejemplo, porque otra búsqueda la sustituye) no
    // es un fallo de la API y no debe abrir el cortocircuito. Un 4xx esperado
    // (404, 409, 401…) tampoco: el cortocircuito es para fallos de transporte,
    // timeout, 408, 429 y 5xx, igual que los reintentos.
    private static bool EsFallo(Outcome<HttpResponseMessage> resultado)
    {
        if (resultado.Exception is not null)
        {
            return resultado.Exception is not OperationCanceledException;
        }

        return resultado.Result is { IsSuccessStatusCode: false } respuesta
            && (respuesta.StatusCode is HttpStatusCode.RequestTimeout
                or HttpStatusCode.TooManyRequests
                or >= HttpStatusCode.InternalServerError);
    }
}
