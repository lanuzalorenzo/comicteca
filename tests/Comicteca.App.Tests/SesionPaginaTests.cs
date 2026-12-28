using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class SesionPaginaTests
{
    private static (SesionPagina Pagina, ServicioSesion Sesion, AlmacenFalso Almacen) Crear()
    {
        var almacen = new AlmacenFalso();
        var sesion = new ServicioSesion(almacen);
        return (new SesionPagina(sesion), sesion, almacen);
    }

    [Fact]
    public async Task Solicitar_clave_abre_el_formulario_sin_guardar()
    {
        var contexto = Crear();

        await contexto.Pagina.AlternarSesionAsync();

        Assert.True(contexto.Pagina.SolicitandoClave);
        Assert.False(contexto.Pagina.HaySesion);
        Assert.Empty(contexto.Almacen.Valores);
    }

    [Fact]
    public async Task Entrar_guarda_la_clave_y_avisa_a_la_pagina()
    {
        var contexto = Crear();
        var cambios = new List<bool>();
        contexto.Pagina.SesionCambiada += hay =>
        {
            cambios.Add(hay);
            return Task.CompletedTask;
        };

        await contexto.Pagina.IniciarSesionAsync("clave-local");

        Assert.True(contexto.Pagina.HaySesion);
        Assert.Equal("propietario", contexto.Pagina.NombreCuenta);
        Assert.False(contexto.Pagina.SolicitandoClave);
        Assert.Equal([true], cambios);
        Assert.Equal("clave-local", contexto.Almacen.Valores[ServicioSesion.ClaveAcceso]);
    }

    [Fact]
    public async Task Confirmar_clave_usa_el_valor_del_formulario()
    {
        var contexto = Crear();
        contexto.Pagina.SolicitarClave();
        contexto.Pagina.ClaveAcceso = "clave-escrita";

        await ((ComandoAsync)contexto.Pagina.ConfirmarClaveCommand).EjecutarAsync();

        Assert.True(contexto.Pagina.HaySesion);
        Assert.Equal("clave-escrita", contexto.Almacen.Valores[ServicioSesion.ClaveAcceso]);
    }

    [Fact]
    public async Task Clave_vacia_muestra_error_y_no_abre_sesion()
    {
        var contexto = Crear();
        contexto.Pagina.SolicitarClave();
        contexto.Pagina.ClaveAcceso = "   ";

        await contexto.Pagina.IniciarSesionAsync(contexto.Pagina.ClaveAcceso);

        Assert.False(contexto.Pagina.HaySesion);
        Assert.Equal("Escribe la clave de acceso.", contexto.Pagina.ErrorSesion);
        Assert.True(contexto.Pagina.HayErrorSesion);
    }

    [Fact]
    public async Task Cancelar_el_formulario_muestra_un_aviso()
    {
        var contexto = Crear();
        contexto.Pagina.SolicitarClave();

        await ((ComandoAsync)contexto.Pagina.CancelarClaveCommand).EjecutarAsync();

        Assert.False(contexto.Pagina.SolicitandoClave);
        Assert.False(contexto.Pagina.HaySesion);
        Assert.Contains("cancelado", contexto.Pagina.AvisoSesion!, StringComparison.OrdinalIgnoreCase);
        Assert.False(contexto.Pagina.HayErrorSesion);
    }

    [Fact]
    public async Task Alternar_sale_y_limpia_el_almacen()
    {
        var contexto = Crear();
        await contexto.Pagina.IniciarSesionAsync("clave-local");

        await contexto.Pagina.AlternarSesionAsync();

        Assert.False(contexto.Pagina.HaySesion);
        Assert.True(contexto.Pagina.SinSesion);
        Assert.Empty(contexto.Almacen.Valores);
    }

    [Fact]
    public async Task Rechazo_de_la_api_limpia_y_vuelve_a_pedir_la_clave()
    {
        var contexto = Crear();
        await contexto.Pagina.IniciarSesionAsync("clave-local");

        await contexto.Pagina.CaducarAsync();

        Assert.False(contexto.Pagina.HaySesion);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.True(contexto.Pagina.SolicitandoClave);
        Assert.Contains("clave local no es válida", contexto.Pagina.ErrorSesion!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Menu_abre_y_cierra_y_se_cierra_al_perder_sesion()
    {
        var contexto = Crear();
        await contexto.Pagina.IniciarSesionAsync("clave-local");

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

        await contexto.Pagina.IniciarSesionAsync("clave-local");

        Assert.Equal("Cuenta de propietario", contexto.Pagina.DescripcionCuenta);
    }

    [Fact]
    public async Task Restaurar_recupera_la_sesion_guardada()
    {
        var contexto = Crear();
        contexto.Almacen.Valores[ServicioSesion.ClaveAcceso] = "clave-local";

        await contexto.Pagina.RestaurarAsync();

        Assert.True(contexto.Pagina.HaySesion);
        Assert.Equal("propietario", contexto.Pagina.NombreCuenta);
    }
}
