using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ServicioSesionTests
{
    private readonly RelojFalso _reloj = new(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Iniciar_guarda_token_cuenta_y_caducidad_en_el_almacen()
    {
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Token = new TokenAcceso("token-uno", _reloj.Ahora.AddHours(1), "Cuenta"),
        };
        var sesion = new ServicioSesion(autenticacion, almacen, _reloj);

        await sesion.IniciarSesionAsync();

        Assert.Equal("token-uno", almacen.Valores[ServicioSesion.ClaveToken]);
        Assert.Equal("Cuenta", almacen.Valores[ServicioSesion.ClaveCuenta]);
        Assert.Equal("Cuenta", sesion.NombreCuenta);
        Assert.True(sesion.HaySesion);
        Assert.Equal(_reloj.Ahora.AddHours(1), sesion.CaducidadToken);
    }

    [Fact]
    public async Task El_token_vigente_se_devuelve_sin_renovar()
    {
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Token = new TokenAcceso("token-uno", _reloj.Ahora.AddHours(1), "Cuenta"),
        };
        var sesion = new ServicioSesion(autenticacion, almacen, _reloj);
        await sesion.IniciarSesionAsync();

        var token = await sesion.ObtenerTokenAsync();

        Assert.Equal("token-uno", token);
        Assert.Equal(0, autenticacion.VecesRenovado);
    }

    [Fact]
    public async Task Cerca_de_caducar_se_renueva_en_silencio()
    {
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Token = new TokenAcceso("token-uno", _reloj.Ahora.AddMinutes(1), "Cuenta"),
            Renovado = new TokenAcceso("token-dos", _reloj.Ahora.AddHours(1), "Cuenta"),
        };
        var sesion = new ServicioSesion(autenticacion, almacen, _reloj);
        await sesion.IniciarSesionAsync();

        var token = await sesion.ObtenerTokenAsync();

        Assert.Equal("token-dos", token);
        Assert.Equal(1, autenticacion.VecesRenovado);
        Assert.Equal("token-dos", almacen.Valores[ServicioSesion.ClaveToken]);
    }

    [Fact]
    public async Task Sin_renovacion_posible_limpia_la_sesion()
    {
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Token = new TokenAcceso("token-uno", _reloj.Ahora.AddMinutes(1), "Cuenta"),
            Renovado = null,
        };
        var sesion = new ServicioSesion(autenticacion, almacen, _reloj);
        await sesion.IniciarSesionAsync();

        var token = await sesion.ObtenerTokenAsync();

        Assert.Null(token);
        Assert.False(sesion.HaySesion);
        Assert.DoesNotContain(ServicioSesion.ClaveToken, almacen.Valores.Keys);
        Assert.Contains(ServicioSesion.ClaveToken, almacen.Borradas);
    }

    [Fact]
    public async Task Restaurar_recupera_la_sesion_guardada()
    {
        var almacen = new AlmacenFalso();
        almacen.Valores[ServicioSesion.ClaveToken] = "guardado";
        almacen.Valores[ServicioSesion.ClaveCuenta] = "Cuenta";
        almacen.Valores[ServicioSesion.ClaveExpira] = _reloj.Ahora.AddHours(2).ToString("O");
        var sesion = new ServicioSesion(new AutenticacionFalsa(), almacen, _reloj);

        await sesion.RestaurarAsync();

        Assert.True(sesion.HaySesion);
        Assert.Equal("Cuenta", sesion.NombreCuenta);
        Assert.Equal("guardado", await sesion.ObtenerTokenAsync());
    }

    [Fact]
    public async Task Cerrar_limpia_el_almacen_y_MSAL()
    {
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa();
        var sesion = new ServicioSesion(autenticacion, almacen, _reloj);
        await sesion.IniciarSesionAsync();

        await sesion.CerrarSesionAsync();

        Assert.True(autenticacion.CerrarLlamado);
        Assert.False(sesion.HaySesion);
        Assert.Empty(almacen.Valores);
        Assert.Contains(ServicioSesion.ClaveToken, almacen.Borradas);
        Assert.Contains(ServicioSesion.ClaveCuenta, almacen.Borradas);
    }

    [Fact]
    public async Task El_almacen_respeta_la_cancelacion()
    {
        var sesion = new ServicioSesion(new AutenticacionFalsa(), new AlmacenFalso(), _reloj);
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sesion.RestaurarAsync(cancelacion.Token));
    }

    [Fact]
    public async Task Una_caducidad_guardada_ilegible_no_rompe_la_sesion()
    {
        var almacen = new AlmacenFalso();
        almacen.Valores[ServicioSesion.ClaveToken] = "guardado";
        almacen.Valores[ServicioSesion.ClaveCuenta] = "Cuenta";
        almacen.Valores[ServicioSesion.ClaveExpira] = "no-es-una-fecha";
        var sesion = new ServicioSesion(new AutenticacionFalsa(), almacen, _reloj);

        await sesion.RestaurarAsync();

        Assert.True(sesion.HaySesion);
        Assert.Null(sesion.CaducidadToken);
        Assert.Equal("token-renovado", await sesion.ObtenerTokenAsync());
    }

    [Fact]
    public async Task Un_token_sin_cuenta_no_se_considera_sesion()
    {
        var almacen = new AlmacenFalso();
        almacen.Valores[ServicioSesion.ClaveToken] = "guardado";
        almacen.Valores[ServicioSesion.ClaveExpira] = _reloj.Ahora.AddHours(1).ToString("O");
        var sesion = new ServicioSesion(new AutenticacionFalsa(), almacen, _reloj);

        await sesion.RestaurarAsync();

        Assert.False(sesion.HaySesion);
        Assert.Equal("guardado", await sesion.ObtenerTokenAsync());
    }

    [Fact]
    public async Task El_cierre_limpia_aunque_MSAL_falle()
    {
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsaQueFalla();
        var sesion = new ServicioSesion(autenticacion, almacen, _reloj);
        almacen.Valores[ServicioSesion.ClaveToken] = "guardado";
        await sesion.RestaurarAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => sesion.CerrarSesionAsync());

        Assert.Empty(almacen.Valores);
    }

    private sealed class AutenticacionFalsaQueFalla : IAutenticacion
    {
        public Task<TokenAcceso> IniciarSesionAsync(CancellationToken ct = default) =>
            throw new InvalidOperationException("fallo");

        public Task<TokenAcceso?> RenovarAsync(CancellationToken ct = default) =>
            Task.FromResult<TokenAcceso?>(null);

        public Task CerrarSesionAsync(CancellationToken ct = default) =>
            throw new InvalidOperationException("fallo");
    }
}
