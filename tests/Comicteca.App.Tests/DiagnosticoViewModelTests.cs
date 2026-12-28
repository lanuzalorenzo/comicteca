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

        if (conSesion)
        {
            almacen.Valores[ServicioSesion.ClaveAcceso] = "clave-local-secreta";
        }

        var sesion = new ServicioSesion(almacen);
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
    public async Task Sin_sesion_lo_dice_sin_exponer_claves()
    {
        var contexto = Crear(conSesion: false);

        await contexto.Vm.CargarAsync();

        Assert.Equal("Sin sesión", contexto.Vm.EstadoSesion);
        Assert.DoesNotContain("clave-local-secreta", contexto.Vm.TextoDiagnostico, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_sesion_local_aparece_en_el_texto_sin_exponer_la_clave()
    {
        var contexto = Crear();

        await contexto.Vm.CargarAsync();

        Assert.Equal("Clave local guardada", contexto.Vm.EstadoSesion);
        Assert.Contains("Sesión: Clave local guardada", contexto.Vm.TextoDiagnostico, StringComparison.Ordinal);
        Assert.DoesNotContain("clave-local-secreta", contexto.Vm.TextoDiagnostico, StringComparison.Ordinal);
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
        Assert.DoesNotContain("clave-local-secreta", copiado, StringComparison.Ordinal);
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

    [Fact]
    public async Task La_sesion_entra_muestra_caducidad_sin_exponer_el_token()
    {
        var reloj = new RelojFalso(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Resultado = new TokenAcceso(
                "token-entra-secreto",
                reloj.Ahora.AddHours(1),
                "persona@example.test"),
        };
        using var sesion = new ServicioSesion(autenticacion, almacen, reloj);
        await sesion.IniciarSesionAsync();
        var comprobador = new ComprobadorDeSalud(
            new HttpClient(ServidorFalso.ConRespuesta(HttpStatusCode.OK))
            {
                BaseAddress = new Uri("https://api.example.test/"),
            },
            reloj);
        var interaccion = new InteraccionFalsa();
        var vm = new DiagnosticoViewModel(
            new ConfiguracionApp
            {
                Modo = ConfiguracionApp.ModoEntraId,
                Authority = "https://login.example.test/tenant/v2.0",
                ClientId = "11111111-1111-1111-1111-111111111111",
                ApiScope = "api://comicteca/.default",
                ApiBaseUrl = "https://api.example.test",
            },
            comprobador,
            new SesionPagina(sesion),
            new VersionFalsa("0.1.0"))
        {
            Interaccion = interaccion,
        };

        await vm.CargarAsync();
        await vm.CopiarAsync();

        Assert.StartsWith("Token de Entra ID", vm.EstadoSesion, StringComparison.Ordinal);
        Assert.Contains("caduca", vm.EstadoSesion, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token-entra-secreto", vm.TextoDiagnostico, StringComparison.Ordinal);
        var copiado = Assert.Single(interaccion.Copiado);
        Assert.DoesNotContain("token-entra-secreto", copiado, StringComparison.Ordinal);
        Assert.DoesNotContain("persona@example.test", copiado, StringComparison.Ordinal);
    }
}
