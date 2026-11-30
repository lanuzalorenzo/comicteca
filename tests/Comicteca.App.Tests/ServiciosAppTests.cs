using Comicteca.App.Core;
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
}
