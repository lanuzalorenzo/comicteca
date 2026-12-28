using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ServicioSesionTests
{
    [Fact]
    public async Task Iniciar_guarda_la_clave_y_la_cuenta_local()
    {
        var almacen = new AlmacenFalso();
        using var sesion = new ServicioSesion(almacen);

        await sesion.IniciarSesionAsync("clave-uno");

        Assert.Equal("clave-uno", almacen.Valores[ServicioSesion.ClaveAcceso]);
        Assert.Equal(ServicioSesion.CuentaLocal, sesion.NombreCuenta);
        Assert.True(sesion.HaySesion);
        Assert.Equal("clave-uno", await sesion.ObtenerTokenAsync());
    }

    [Fact]
    public async Task Normaliza_los_espacios_de_la_clave()
    {
        var almacen = new AlmacenFalso();
        using var sesion = new ServicioSesion(almacen);

        await sesion.IniciarSesionAsync("  clave-uno  ");

        Assert.Equal("clave-uno", almacen.Valores[ServicioSesion.ClaveAcceso]);
        Assert.Equal("clave-uno", await sesion.ObtenerTokenAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Rechaza_una_clave_vacia(string clave)
    {
        using var sesion = new ServicioSesion(new AlmacenFalso());

        await Assert.ThrowsAsync<ArgumentException>(() => sesion.IniciarSesionAsync(clave));
        Assert.False(sesion.HaySesion);
    }

    [Fact]
    public async Task Restaurar_recupera_la_clave_guardada()
    {
        var almacen = new AlmacenFalso();
        almacen.Valores[ServicioSesion.ClaveAcceso] = "guardado";
        using var sesion = new ServicioSesion(almacen);

        await sesion.RestaurarAsync();

        Assert.True(sesion.HaySesion);
        Assert.Equal(ServicioSesion.CuentaLocal, sesion.NombreCuenta);
        Assert.Equal("guardado", await sesion.ObtenerTokenAsync());
    }

    [Fact]
    public async Task Restaurar_sin_clave_no_abre_sesion()
    {
        using var sesion = new ServicioSesion(new AlmacenFalso());

        await sesion.RestaurarAsync();

        Assert.False(sesion.HaySesion);
        Assert.Null(sesion.NombreCuenta);
        Assert.Null(await sesion.ObtenerTokenAsync());
    }

    [Fact]
    public async Task Restaurar_limpia_restos_de_la_sesion_anterior()
    {
        var almacen = new AlmacenFalso();
        almacen.Valores["comicteca.token"] = "token-viejo";
        almacen.Valores["comicteca.cuenta"] = "cuenta-vieja";
        almacen.Valores["comicteca.expira"] = "2026-11-28T11:00:00Z";
        almacen.Valores[ServicioSesion.ClaveAcceso] = "guardado";
        using var sesion = new ServicioSesion(almacen);

        await sesion.RestaurarAsync();

        Assert.DoesNotContain("comicteca.token", almacen.Valores.Keys);
        Assert.DoesNotContain("comicteca.cuenta", almacen.Valores.Keys);
        Assert.DoesNotContain("comicteca.expira", almacen.Valores.Keys);
        Assert.True(sesion.HaySesion);
    }

    [Fact]
    public async Task Cerrar_limpia_el_almacen_y_la_sesion()
    {
        var almacen = new AlmacenFalso();
        using var sesion = new ServicioSesion(almacen);
        await sesion.IniciarSesionAsync("clave-uno");

        await sesion.CerrarSesionAsync();

        Assert.False(sesion.HaySesion);
        Assert.Null(sesion.NombreCuenta);
        Assert.Empty(almacen.Valores);
        Assert.Contains(ServicioSesion.ClaveAcceso, almacen.Borradas);
    }

    [Fact]
    public async Task El_almacen_respeta_la_cancelacion()
    {
        using var sesion = new ServicioSesion(new AlmacenFalso());
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sesion.RestaurarAsync(cancelacion.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sesion.IniciarSesionAsync("clave", cancelacion.Token));
    }

    private static ServicioSesion Entra(
        AutenticacionFalsa autenticacion,
        AlmacenFalso almacen,
        RelojFalso reloj) =>
        new(autenticacion, almacen, reloj);

    private static RelojFalso RelojDePrueba() =>
        new(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));

    private static TokenAcceso Token(string valor = "token-entra", int minutos = 60) =>
        new(valor, RelojDePrueba().Ahora.AddMinutes(minutos), "persona@example.test");

    [Fact]
    public async Task Entra_inicia_guarda_el_token_y_no_la_clave()
    {
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa { Resultado = Token() };
        using var sesion = Entra(autenticacion, almacen, RelojDePrueba());

        await sesion.IniciarSesionAsync();

        Assert.True(sesion.EsEntraId);
        Assert.Equal(ConfiguracionApp.ModoEntraId, sesion.Modo);
        Assert.True(sesion.HaySesion);
        Assert.Equal("persona@example.test", sesion.NombreCuenta);
        Assert.Equal("token-entra", almacen.Valores[ServicioSesion.ClaveToken]);
        Assert.Equal("persona@example.test", almacen.Valores[ServicioSesion.ClaveCuenta]);
        Assert.DoesNotContain(ServicioSesion.ClaveAcceso, almacen.Valores.Keys);
        Assert.Equal("token-entra", await sesion.ObtenerTokenAsync());
        Assert.Equal(Token().Expira, sesion.CaducidadToken);
        Assert.Equal(1, autenticacion.VecesIniciar);
    }

    [Fact]
    public async Task Entra_rechaza_una_clave_local()
    {
        using var sesion = Entra(new AutenticacionFalsa(), new AlmacenFalso(), RelojDePrueba());

        await Assert.ThrowsAsync<InvalidOperationException>(() => sesion.IniciarSesionAsync("clave-local"));
        Assert.False(sesion.HaySesion);
    }

    [Fact]
    public async Task Entra_rechaza_un_token_vacio()
    {
        var autenticacion = new AutenticacionFalsa { Resultado = Token("   ") };
        using var sesion = Entra(autenticacion, new AlmacenFalso(), RelojDePrueba());

        await Assert.ThrowsAsync<InvalidOperationException>(() => sesion.IniciarSesionAsync());
        Assert.False(sesion.HaySesion);
    }

    [Fact]
    public async Task Local_rechaza_el_inicio_de_sesion_sin_clave()
    {
        using var sesion = new ServicioSesion(new AlmacenFalso());

        await Assert.ThrowsAsync<InvalidOperationException>(() => sesion.IniciarSesionAsync());
        Assert.False(sesion.EsEntraId);
    }

    [Fact]
    public async Task Entra_restaura_el_token_y_descarta_restos_locales()
    {
        var almacen = new AlmacenFalso();
        almacen.Valores[ServicioSesion.ClaveToken] = "token-guardado";
        almacen.Valores[ServicioSesion.ClaveCuenta] = "cuenta@example.test";
        almacen.Valores[ServicioSesion.ClaveExpira] = RelojDePrueba().Ahora.AddHours(1).ToString("O");
        almacen.Valores[ServicioSesion.ClaveAcceso] = "clave-vieja";
        using var sesion = Entra(new AutenticacionFalsa(), almacen, RelojDePrueba());

        await sesion.RestaurarAsync();

        Assert.True(sesion.HaySesion);
        Assert.Equal("cuenta@example.test", sesion.NombreCuenta);
        Assert.Equal("token-guardado", await sesion.ObtenerTokenAsync());
        Assert.DoesNotContain(ServicioSesion.ClaveAcceso, almacen.Valores.Keys);
        Assert.Equal(RelojDePrueba().Ahora.AddHours(1), sesion.CaducidadToken);
    }

    [Fact]
    public async Task Entra_renueva_en_silencio_antes_de_caducar()
    {
        var reloj = RelojDePrueba();
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Resultado = Token("token-uno", 10),
            Renovado = Token("token-dos", 60),
        };
        using var sesion = Entra(autenticacion, almacen, reloj);
        await sesion.IniciarSesionAsync();

        reloj.Avanzar(TimeSpan.FromMinutes(9));

        Assert.Equal("token-dos", await sesion.ObtenerTokenAsync());
        Assert.Equal("token-dos", almacen.Valores[ServicioSesion.ClaveToken]);
        Assert.Equal(1, autenticacion.VecesRenovar);
    }

    [Fact]
    public async Task Entra_sin_renovacion_cierra_la_sesion_y_limpia_el_almacen()
    {
        var reloj = RelojDePrueba();
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa { Resultado = Token(minutos: 1) };
        using var sesion = Entra(autenticacion, almacen, reloj);
        await sesion.IniciarSesionAsync();

        Assert.Null(await sesion.ObtenerTokenAsync());
        Assert.False(sesion.HaySesion);
        Assert.Null(sesion.NombreCuenta);
        Assert.Empty(almacen.Valores);
    }

    [Fact]
    public async Task Entra_con_caducidad_ilegible_renueva_antes_de_usar()
    {
        var almacen = new AlmacenFalso();
        almacen.Valores[ServicioSesion.ClaveToken] = "token-guardado";
        almacen.Valores[ServicioSesion.ClaveExpira] = "no-es-fecha";
        var autenticacion = new AutenticacionFalsa { Renovado = Token("token-nuevo") };
        using var sesion = Entra(autenticacion, almacen, RelojDePrueba());

        await sesion.RestaurarAsync();

        Assert.Equal("token-nuevo", await sesion.ObtenerTokenAsync());
        Assert.Equal(1, autenticacion.VecesRenovar);
    }

    [Fact]
    public async Task Entra_cerrar_limpia_aunque_msal_falle()
    {
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Resultado = Token(),
            ErrorCerrar = new InvalidOperationException("MSAL caído"),
        };
        using var sesion = Entra(autenticacion, almacen, RelojDePrueba());
        await sesion.IniciarSesionAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => sesion.CerrarSesionAsync());

        Assert.False(sesion.HaySesion);
        Assert.Null(sesion.NombreCuenta);
        Assert.Empty(almacen.Valores);
        Assert.Equal(1, autenticacion.VecesCerrar);
    }

    [Fact]
    public async Task Local_limpia_los_restos_de_entra_al_restaurar()
    {
        var almacen = new AlmacenFalso();
        almacen.Valores[ServicioSesion.ClaveToken] = "token-viejo";
        almacen.Valores[ServicioSesion.ClaveCuenta] = "cuenta-vieja";
        almacen.Valores[ServicioSesion.ClaveExpira] = "2026-11-28T11:00:00Z";
        using var sesion = new ServicioSesion(almacen);

        await sesion.RestaurarAsync();

        Assert.False(sesion.HaySesion);
        Assert.Empty(almacen.Valores);
        Assert.Contains(ServicioSesion.ClaveToken, almacen.Borradas);
    }
}
