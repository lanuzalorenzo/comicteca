using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class SesionPaginaTests
{
    private static (SesionPagina Pagina, ServicioSesion Sesion, AlmacenFalso Almacen, AutenticacionFalsa Auth) Crear()
    {
        var reloj = new RelojFalso(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
        var almacen = new AlmacenFalso();
        var auth = new AutenticacionFalsa
        {
            Token = new TokenAcceso("token", reloj.Ahora.AddHours(1), "Cuenta"),
        };
        var sesion = new ServicioSesion(auth, almacen, reloj);
        return (new SesionPagina(sesion), sesion, almacen, auth);
    }

    [Fact]
    public async Task Entrar_guarda_y_avisa_a_la_pagina()
    {
        var contexto = Crear();
        var cambios = new List<bool>();
        contexto.Pagina.SesionCambiada += hay =>
        {
            cambios.Add(hay);
            return Task.CompletedTask;
        };

        await contexto.Pagina.IniciarSesionAsync();

        Assert.True(contexto.Pagina.HaySesion);
        Assert.Equal("Cuenta", contexto.Pagina.NombreCuenta);
        Assert.Equal([true], cambios);
        Assert.Equal("token", contexto.Almacen.Valores[ServicioSesion.ClaveToken]);
    }

    [Fact]
    public async Task Alternar_sale_y_limpia_el_almacen()
    {
        var contexto = Crear();
        await contexto.Pagina.IniciarSesionAsync();

        await contexto.Pagina.AlternarSesionAsync();

        Assert.False(contexto.Pagina.HaySesion);
        Assert.True(contexto.Pagina.SinSesion);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.True(contexto.Auth.CerrarLlamado);
    }

    [Fact]
    public async Task Cancelar_muestra_un_aviso()
    {
        var contexto = Crear();
        contexto.Auth.Cancelar = true;

        await contexto.Pagina.IniciarSesionAsync();

        Assert.Contains("cancelado", contexto.Pagina.AvisoSesion!, StringComparison.OrdinalIgnoreCase);
        Assert.False(contexto.Pagina.HaySesion);
    }

    [Fact]
    public async Task Un_fallo_muestra_el_error()
    {
        var contexto = Crear();
        contexto.Auth.Token = null;

        await contexto.Pagina.IniciarSesionAsync();

        Assert.Contains("No se pudo iniciar sesión", contexto.Pagina.ErrorSesion!, StringComparison.Ordinal);
        Assert.True(contexto.Pagina.HayErrorSesion);
    }

    [Fact]
    public async Task Caducar_limpia_y_deja_el_mensaje()
    {
        var contexto = Crear();
        await contexto.Pagina.IniciarSesionAsync();

        await contexto.Pagina.CaducarAsync();

        Assert.False(contexto.Pagina.HaySesion);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Contains("caducado", contexto.Pagina.ErrorSesion!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Menu_abre_y_cierra_y_se_cierra_al_perder_sesion()
    {
        var contexto = Crear();
        await contexto.Pagina.IniciarSesionAsync();

        contexto.Pagina.AbrirMenu();
        Assert.True(contexto.Pagina.MenuAbierto);

        contexto.Pagina.CerrarMenu();
        Assert.False(contexto.Pagina.MenuAbierto);

        contexto.Pagina.AbrirMenu();
        await contexto.Pagina.AlternarSesionAsync();
        Assert.False(contexto.Pagina.MenuAbierto);
    }

    [Fact]
    public async Task Descripcion_de_cuenta_para_el_boton_de_la_cabecera()
    {
        var contexto = Crear();
        Assert.Equal("Cuenta", contexto.Pagina.DescripcionCuenta);

        await contexto.Pagina.IniciarSesionAsync();

        Assert.Equal("Cuenta de Cuenta", contexto.Pagina.DescripcionCuenta);
    }

    [Fact]
    public async Task Restaurar_recupera_la_cuenta()
    {
        var contexto = Crear();
        contexto.Almacen.Valores[ServicioSesion.ClaveToken] = "token";
        contexto.Almacen.Valores[ServicioSesion.ClaveCuenta] = "Cuenta";
        contexto.Almacen.Valores[ServicioSesion.ClaveExpira] =
            new DateTimeOffset(2026, 11, 28, 11, 0, 0, TimeSpan.Zero).ToString("O");

        await contexto.Pagina.RestaurarAsync();

        Assert.True(contexto.Pagina.HaySesion);
        Assert.Equal("Cuenta", contexto.Pagina.NombreCuenta);
    }
}
