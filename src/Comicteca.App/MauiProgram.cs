using Comicteca.App.Core;
using Comicteca.App.Pages;
using Comicteca.App.Servicios;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using ZXing.Net.Maui.Controls;

namespace Comicteca.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseBarcodeReader();

        using var baseJson = Recurso("appsettings.json")
            ?? throw new InvalidOperationException("Falta el recurso embebido appsettings.json.");
        using var localJson = Recurso("appsettings.Local.json");

        var registro = Registro.Crear(Path.Combine(FileSystem.Current.AppDataDirectory, "registro"));
        builder.Logging.ClearProviders();
        builder.Logging.AddSerilog(registro, dispose: true);

        builder.Services.AddTransient<PantallaSinConfiguracionPage>();

        ConfiguracionApp configuracion;
        try
        {
            var cargada = ConfiguracionApp.Cargar(baseJson, localJson);
            if (cargada.Faltan.Count > 0)
            {
                builder.Services.AddSingleton(new ConfiguracionAusente(cargada.Faltan));
                return builder.Build();
            }

            configuracion = ConfiguracionApp.Desde(cargada.Configuracion);
        }
        catch (ConfiguracionInvalidaException ex)
        {
            builder.Services.AddSingleton(new ConfiguracionAusente([], ex.Message));
            return builder.Build();
        }

        builder.Services.AddSingleton(configuracion);
        builder.Services.AddSingleton<IAlmacenSeguro, AlmacenSeguro>();
        if (configuracion.EsEntraId)
        {
            builder.Services.AddSingleton<IAutenticacion>(_ => new AutenticacionMsal(configuracion));
            builder.Services.AddSingleton(servicios =>
                new ServicioSesion(
                    servicios.GetRequiredService<IAutenticacion>(),
                    servicios.GetRequiredService<IAlmacenSeguro>()));
        }
        else
        {
            builder.Services.AddSingleton(servicios =>
                new ServicioSesion(servicios.GetRequiredService<IAlmacenSeguro>()));
        }

        builder.Services.AddSingleton<IVersionApp, VersionApp>();
        builder.Services.AgregarComicteca(configuracion);

        // Escáner local con cámara trasera; el permiso se pide solo al pulsar
        // «Escanear» y cualquier fallo cae a la entrada manual del código.
        builder.Services.AddSingleton<IEscannerDeCodigo, EscanerDeCodigoAndroid>();

        builder.Services.AddTransient<InicioPage>();
        builder.Services.AddTransient<ObraPage>();
        builder.Services.AddTransient<BibliotecaPage>();
        builder.Services.AddTransient<CuarentenaPage>();
        builder.Services.AddTransient<DiagnosticoPage>();
        builder.Services.AddTransient<PrivacidadPage>();

        if (configuracion.OtlpEndpoint is not null)
        {
            builder.Services.AddSingleton(CrearTelemetria(configuracion.OtlpEndpoint));
        }

        return builder.Build();
    }

    private static Stream? Recurso(string nombre) =>
        typeof(MauiProgram).Assembly.GetManifestResourceStream($"Comicteca.App.{nombre}");

    private static ProveedoresTelemetria CrearTelemetria(string endpoint)
    {
        var recurso = ResourceBuilder.CreateDefault().AddService("comicteca-android");

        var trazas = Sdk.CreateTracerProviderBuilder()
            .SetResourceBuilder(recurso)
            .AddSource(TelemetriaApi.NombreFuente)
            .AddOtlpExporter(opciones => opciones.Endpoint = new Uri(endpoint))
            .Build();

        var metricas = Sdk.CreateMeterProviderBuilder()
            .SetResourceBuilder(recurso)
            .AddMeter(TelemetriaApi.NombreMedidor)
            .AddOtlpExporter(opciones => opciones.Endpoint = new Uri(endpoint))
            .Build();

        return new ProveedoresTelemetria(trazas, metricas);
    }
}
