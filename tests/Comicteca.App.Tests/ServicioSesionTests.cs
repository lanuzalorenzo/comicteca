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
}
