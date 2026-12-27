using System.Net;
using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class DiagnosticoViewModelTests
{
    private sealed record Contexto(
        DiagnosticoViewModel Vm,
        ServicioSesion Sesion,
        InteraccionFalsa Interaccion,
        RelojFalso Reloj);

    private static Contexto Crear(
        ServidorFalso? salud = null,
        bool conSesion = true,
        ConfiguracionApp? configuracion = null)
    {
        var reloj = new RelojFalso(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Token = new TokenAcceso("token", reloj.Ahora.AddHours(1), "Cuenta"),
        };

        if (conSesion)
        {
            almacen.Valores[ServicioSesion.ClaveToken] = "token";
            almacen.Valores[ServicioSesion.ClaveCuenta] = "Cuenta";
            almacen.Valores[ServicioSesion.ClaveExpira] = reloj.Ahora.AddHours(1).ToString("O");
        }

        var sesion = new ServicioSesion(autenticacion, almacen, reloj);
        sesion.RestaurarAsync().GetAwaiter().GetResult();

        var comprobador = new ComprobadorDeSalud(
            new HttpClient(salud ?? ServidorFalso.ConRespuesta(HttpStatusCode.OK))
            {
                BaseAddress = new Uri("https://api.example.test/"),
            },
            reloj);

        var vm = new DiagnosticoViewModel(
            configuracion ?? ConfiguracionDePrueba(),
            comprobador,
            new SesionPagina(sesion),
            new VersionFalsa("0.1.0"));

        var interaccion = new InteraccionFalsa();
        vm.Interaccion = interaccion;

        return new Contexto(vm, sesion, interaccion, reloj);
    }

    private static ConfiguracionApp ConfiguracionDePrueba() => new()
    {
        Authority = "https://login.example.test/v2.0",
        ClientId = "00000000-0000-0000-0000-000000000001",
        ApiScope = "api://comicteca-api/acceso",
        ApiBaseUrl = "https://api.example.test",
    };

    [Fact]
    public async Task Muestra_version_api_estado_y_latencia()
    {
        var contexto = Crear();

        await contexto.Vm.CargarAsync();

        Assert.Equal("Comicteca 0.1.0", contexto.Vm.Version);
        Assert.Equal("https://api.example.test", contexto.Vm.ApiBase);
        Assert.Equal("Sana", contexto.Vm.EstadoApi);
        Assert.True(contexto.Vm.EstadoSano);
        Assert.False(contexto.Vm.EstadoConProblemas);
        Assert.False(contexto.Vm.EstadoSinComprobar);
        Assert.Contains("ms", contexto.Vm.Latencia, StringComparison.Ordinal);
        Assert.Equal("La API responde", contexto.Vm.Conectividad);
        Assert.NotEqual("—", contexto.Vm.Comprobado);
    }

    [Fact]
    public async Task Sin_sesion_lo_dice_sin_exponer_token()
    {
        var contexto = Crear(conSesion: false);

        await contexto.Vm.CargarAsync();

        Assert.Equal("Sin sesión", contexto.Vm.CaducidadToken);
        Assert.DoesNotContain("token-de-prueba", contexto.Vm.TextoDiagnostico, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_caducidad_del_token_aparece_en_el_texto()
    {
        var contexto = Crear();

        await contexto.Vm.CargarAsync();

        Assert.Contains("2026-11-28 11:00 UTC", contexto.Vm.TextoDiagnostico, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Copia_el_diagnostico_sin_secretos()
    {
        var contexto = Crear();
        await contexto.Vm.CargarAsync();

        await contexto.Vm.CopiarAsync();

        var copiado = Assert.Single(contexto.Interaccion.Copiado);
        Assert.Contains("Comicteca 0.1.0", copiado, StringComparison.Ordinal);
        Assert.Contains("https://api.example.test", copiado, StringComparison.Ordinal);
        Assert.DoesNotContain("token-de-prueba", copiado, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", copiado, StringComparison.Ordinal);
        Assert.Single(contexto.Interaccion.Avisos);
    }

    [Fact]
    public async Task Una_api_caida_se_refleja_en_el_diagnostico()
    {
        var contexto = Crear(ServidorFalso.ConRespuesta(HttpStatusCode.ServiceUnavailable));

        await contexto.Vm.CargarAsync();

        Assert.Equal("Con problemas", contexto.Vm.EstadoApi);
        Assert.False(contexto.Vm.EstadoSano);
        Assert.True(contexto.Vm.EstadoConProblemas);
        Assert.False(contexto.Vm.EstadoSinComprobar);
        Assert.Contains("503", contexto.Vm.Conectividad, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_fallo_al_comprobar_no_rompe_la_pantalla()
    {
        var contexto = Crear(new ServidorFalso((_, _) => throw new HttpRequestException("sin red")));

        await contexto.Vm.CargarAsync();

        Assert.Equal("Con problemas", contexto.Vm.EstadoApi);
        Assert.False(contexto.Vm.Cargando);
    }

    [Fact]
    public async Task Un_error_inesperado_se_refleja_sin_romper()
    {
        var contexto = Crear(new ServidorFalso((_, _) => throw new InvalidOperationException("fallo")));

        await contexto.Vm.CargarAsync();

        Assert.Equal("Sin comprobar", contexto.Vm.EstadoApi);
        Assert.False(contexto.Vm.EstadoSano);
        Assert.False(contexto.Vm.EstadoConProblemas);
        Assert.True(contexto.Vm.EstadoSinComprobar);
        Assert.Contains("No se pudo comprobar", contexto.Vm.Conectividad, StringComparison.Ordinal);
    }
}
