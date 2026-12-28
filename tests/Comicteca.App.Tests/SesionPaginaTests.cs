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

    private static (SesionPagina Pagina, ServicioSesion Sesion, AlmacenFalso Almacen, AutenticacionFalsa Autenticacion, RelojFalso Reloj) CrearEntra()
    {
        var almacen = new AlmacenFalso();
        var reloj = new RelojFalso(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
        var autenticacion = new AutenticacionFalsa
        {
            Resultado = new TokenAcceso(
                "token-entra-secreto",
                reloj.Ahora.AddHours(1),
                "persona@example.test"),
        };
        var sesion = new ServicioSesion(autenticacion, almacen, reloj);
        return (new SesionPagina(sesion), sesion, almacen, autenticacion, reloj);
    }

    [Fact]
    public async Task Entra_abre_el_navegador_y_guarda_el_token()
    {
        var contexto = CrearEntra();
        var cambios = new List<bool>();
        contexto.Pagina.SesionCambiada += hay =>
        {
            cambios.Add(hay);
            return Task.CompletedTask;
        };

        await contexto.Pagina.AlternarSesionAsync();

        Assert.True(contexto.Pagina.EsEntraId);
        Assert.False(contexto.Pagina.SolicitandoClave);
        Assert.True(contexto.Pagina.HaySesion);
        Assert.Equal("persona@example.test", contexto.Pagina.NombreCuenta);
        Assert.Equal([true], cambios);
        Assert.Equal("token-entra-secreto", contexto.Almacen.Valores[ServicioSesion.ClaveToken]);
        Assert.Equal(1, contexto.Autenticacion.VecesIniciar);
    }

    [Fact]
    public async Task Entra_cancelado_muestra_aviso_sin_error()
    {
        var contexto = CrearEntra();
        contexto.Autenticacion.ErrorIniciar = new SesionCanceladaException();

        await contexto.Pagina.IniciarSesionAsync(CancellationToken.None);

        Assert.False(contexto.Pagina.HaySesion);
        Assert.False(contexto.Pagina.HayErrorSesion);
        Assert.Equal("Inicio de sesión cancelado.", contexto.Pagina.AvisoSesion);
        Assert.False(contexto.Pagina.Operando);
    }

    [Fact]
    public async Task Entra_error_generico_no_expone_detalles()
    {
        var contexto = CrearEntra();
        contexto.Autenticacion.ErrorIniciar = new InvalidOperationException("detalle-interno-secreto");

        await contexto.Pagina.IniciarSesionAsync(CancellationToken.None);

        Assert.False(contexto.Pagina.HaySesion);
        Assert.Equal("No se pudo iniciar sesión. Inténtalo de nuevo.", contexto.Pagina.ErrorSesion);
        Assert.DoesNotContain("detalle-interno-secreto", contexto.Pagina.ErrorSesion!, StringComparison.Ordinal);
        Assert.False(contexto.Pagina.Operando);
    }

    [Fact]
    public async Task Entra_caducar_limpia_y_pide_volver_a_entrar()
    {
        var contexto = CrearEntra();
        await contexto.Pagina.IniciarSesionAsync(CancellationToken.None);

        await contexto.Pagina.CaducarAsync();

        Assert.False(contexto.Pagina.HaySesion);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.False(contexto.Pagina.SolicitandoClave);
        Assert.Contains("caducado", contexto.Pagina.ErrorSesion!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, contexto.Autenticacion.VecesCerrar);
    }

    [Fact]
    public async Task Entra_cerrar_sesion_limpia_el_token()
    {
        var contexto = CrearEntra();
        await contexto.Pagina.IniciarSesionAsync(CancellationToken.None);

        await contexto.Pagina.AlternarSesionAsync();

        Assert.False(contexto.Pagina.HaySesion);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Equal(1, contexto.Autenticacion.VecesCerrar);
    }

    [Fact]
    public async Task Entra_no_admite_clave_local_en_el_formulario()
    {
        var contexto = CrearEntra();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => contexto.Pagina.IniciarSesionAsync("clave-local"));
        Assert.False(contexto.Pagina.HaySesion);
    }

    [Fact]
    public async Task Local_sin_clave_abre_el_formulario_desde_el_boton()
    {
        var contexto = Crear();

        await contexto.Pagina.IniciarSesionAsync(CancellationToken.None);

        Assert.True(contexto.Pagina.SolicitandoClave);
        Assert.False(contexto.Pagina.HaySesion);
    }
}
