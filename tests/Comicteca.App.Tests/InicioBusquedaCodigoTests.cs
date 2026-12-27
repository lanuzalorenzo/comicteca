using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Comicteca.Client;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class InicioBusquedaCodigoTests
{
    private const string Codigo = "9780306406157";

    private static readonly Guid FichaId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ObraId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ColeccionId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private sealed record Contexto(
        InicioViewModel Vm,
        ServidorFalso Api,
        SesionPagina Pagina,
        InteraccionFalsa Interaccion,
        EscanerFalso Escaner);

    private static string JsonPaginaVacia() =>
        JsonSerializer.Serialize(PaginaDeMiColeccionDto.Vacia, ContextoJson.Default.PaginaDeMiColeccionDto);

    private static FichaConEstadoDto Ficha(bool tengo = true, bool leido = false) =>
        new(
            FichaId,
            ObraId,
            "Bleach",
            ColeccionId,
            "Bleach",
            "Glénat",
            1,
            "Normal",
            Codigo,
            tengo,
            leido);

    private static string JsonFicha(bool tengo = true, bool leido = false) =>
        JsonSerializer.Serialize(Ficha(tengo, leido), ContextoJson.Default.FichaConEstadoDto);

    private static ServidorFalso ApiDeInicio(
        int estadoCatalogo = 200,
        bool tengo = true,
        bool leido = false) => new((peticion, _) =>
    {
        var ruta = peticion.RequestUri?.AbsolutePath ?? "/";

        if (peticion.Method.Method == "GET" && ruta == "/api/mi-coleccion")
        {
            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPaginaVacia()));
        }

        if (peticion.Method.Method == "GET" && ruta.StartsWith("/api/catalogo/por-codigo/", StringComparison.Ordinal))
        {
            return Task.FromResult((HttpStatusCode)estadoCatalogo == HttpStatusCode.OK
                ? ServidorFalso.Respuesta(HttpStatusCode.OK, JsonFicha(tengo, leido))
                : ServidorFalso.Respuesta((HttpStatusCode)estadoCatalogo, "{}"));
        }

        if (peticion.Method.Method == "PUT" && ruta == $"/api/cuenta/fichas/{FichaId}/estado")
        {
            return Task.FromResult(ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonSerializer.Serialize(new EstadoCuentaDto(false, false), ContextoJson.Default.EstadoCuentaDto)));
        }

        return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
    });

    private static Contexto Crear(ServidorFalso? api = null, bool conSesion = true, EscanerFalso? escaner = null)
    {
        var reloj = new RelojFalso(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero));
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

        var servicio = new ServicioSesion(autenticacion, almacen, reloj);
        var pagina = new SesionPagina(servicio);
        var servidor = api ?? ApiDeInicio();
        var cliente = new ClienteApi(new HttpClient(servidor)
        {
            BaseAddress = new Uri("https://api.example.test/"),
        });
        var comprobador = new ComprobadorDeSalud(
            new HttpClient(ServidorFalso.ConRespuesta(HttpStatusCode.OK, "Healthy"))
            {
                BaseAddress = new Uri("https://api.example.test/"),
            },
            reloj);
        var escanerFalso = escaner ?? new EscanerFalso();

        var vm = new InicioViewModel(
            cliente,
            pagina,
            comprobador,
            NullLogger<InicioViewModel>.Instance,
            escanerFalso);
        var interaccion = new InteraccionFalsa();
        vm.Interaccion = interaccion;
        vm.Activar();
        return new Contexto(vm, servidor, pagina, interaccion, escanerFalso);
    }

    [Fact]
    public async Task Cargar_inicio_no_abre_el_escaner()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();

        Assert.Equal(0, contexto.Escaner.Llamadas);
    }

    [Fact]
    public async Task Codigo_invalido_muestra_error_sin_llamar_a_la_api()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        contexto.Vm.CodigoBusqueda = "123";
        await contexto.Vm.BuscarPorCodigoAsync();

        Assert.Equal(Validacion.NormalizarCodigo("123").Error, contexto.Vm.ErrorCodigo);
        Assert.True(contexto.Vm.HayErrorCodigo);
        Assert.DoesNotContain(contexto.Api.Peticiones, p => p.Ruta.Contains("por-codigo", StringComparison.Ordinal));
        Assert.Empty(contexto.Interaccion.ObrasAbiertas);
        Assert.Empty(contexto.Interaccion.BibliotecasAbiertas);
    }

    [Fact]
    public async Task Codigo_del_catalogo_muestra_la_ficha_y_sus_estados()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        contexto.Vm.CodigoBusqueda = "978-0-306-40615-7";
        await contexto.Vm.BuscarPorCodigoAsync();

        var peticion = Assert.Single(contexto.Api.Peticiones);
        Assert.Equal($"/api/catalogo/por-codigo/{Codigo}", peticion.Ruta);
        Assert.True(contexto.Vm.HayFichaEncontrada);
        Assert.Equal("Bleach", contexto.Vm.TituloEncontrada);
        Assert.Equal("Glénat · Tomo 1 · Normal · Bleach", contexto.Vm.DetalleEncontrada);
        Assert.Equal($"EAN/ISBN: {Codigo}", contexto.Vm.CodigoEncontrada);
        Assert.True(contexto.Vm.TengoEncontrada);
        Assert.False(contexto.Vm.LeidoEncontrada);
        Assert.False(contexto.Vm.HayFaltaEnCatalogo);
        Assert.Empty(contexto.Interaccion.ObrasAbiertas);
        Assert.Empty(contexto.Interaccion.BibliotecasAbiertas);
    }

    [Fact]
    public async Task Codigo_encontrado_avisa_de_permisos_y_habilita_abrir_obra_tras_la_busqueda()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        var cambios = new List<string?>();
        contexto.Vm.PropertyChanged += (_, evento) => cambios.Add(evento.PropertyName);
        var elevaciones = 0;
        contexto.Vm.CambiarTengoEncontradaCommand.CanExecuteChanged += (_, _) => elevaciones += 1;
        contexto.Vm.CambiarLeidoEncontradaCommand.CanExecuteChanged += (_, _) => elevaciones += 1;
        contexto.Vm.AbrirObraEncontradaCommand.CanExecuteChanged += (_, _) => elevaciones += 1;
        contexto.Vm.CodigoBusqueda = Codigo;

        await contexto.Vm.BuscarPorCodigoAsync();

        Assert.True(contexto.Vm.PuedeCambiarEstado);
        Assert.Contains(nameof(InicioViewModel.PuedeCambiarEstado), cambios);
        Assert.True(contexto.Vm.CambiarTengoEncontradaCommand.CanExecute(null));
        Assert.True(contexto.Vm.CambiarLeidoEncontradaCommand.CanExecute(null));
        Assert.True(contexto.Vm.AbrirObraEncontradaCommand.CanExecute(null));
        Assert.True(elevaciones >= 3);
    }

    [Fact]
    public async Task Codigo_inexistente_avisa_de_permiso_para_abrir_el_catalogo()
    {
        var contexto = Crear(api: ApiDeInicio(estadoCatalogo: 404));
        await contexto.Vm.IniciarAsync();
        var elevaciones = 0;
        contexto.Vm.AbrirCatalogoCodigoCommand.CanExecuteChanged += (_, _) => elevaciones += 1;
        contexto.Vm.CodigoBusqueda = Codigo;

        await contexto.Vm.BuscarPorCodigoAsync();

        Assert.True(contexto.Vm.AbrirCatalogoCodigoCommand.CanExecute(null));
        Assert.True(elevaciones > 0);
    }

    [Fact]
    public async Task Codigo_inexistente_avisa_y_permite_abrir_el_catalogo()
    {
        var contexto = Crear(api: ApiDeInicio(estadoCatalogo: 404));
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();
        contexto.Vm.CodigoBusqueda = Codigo;

        await contexto.Vm.BuscarPorCodigoAsync();

        Assert.True(contexto.Vm.HayFaltaEnCatalogo);
        Assert.Equal(MiColeccion.NoEncontrada, contexto.Vm.ErrorCodigo);
        Assert.Equal(Codigo, contexto.Vm.CodigoFaltante);
        Assert.False(contexto.Vm.HayFichaEncontrada);

        await ((ComandoAsync)contexto.Vm.AbrirCatalogoCodigoCommand).EjecutarAsync();

        var apertura = Assert.Single(contexto.Interaccion.BibliotecasAbiertas);
        Assert.Equal(Codigo, apertura.Codigo);
        Assert.False(apertura.Nueva);
        Assert.Null(apertura.FichaId);
    }

    [Fact]
    public async Task Abrir_la_obra_encontrada_usa_id_y_editorial()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        contexto.Vm.CodigoBusqueda = Codigo;
        await contexto.Vm.BuscarPorCodigoAsync();

        await ((ComandoAsync)contexto.Vm.AbrirObraEncontradaCommand).EjecutarAsync();

        var abierta = Assert.Single(contexto.Interaccion.ObrasAbiertas);
        Assert.Equal(ObraId, abierta.ObraId);
        Assert.Equal("Glénat", abierta.Editorial);
    }

    [Fact]
    public async Task Cambiar_estado_de_la_ficha_encontrada_envia_put_y_recarga()
    {
        var servidor = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (peticion.Method.Method == "GET" && ruta == "/api/mi-coleccion")
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPaginaVacia()));
            }

            if (peticion.Method.Method == "GET" && ruta.StartsWith("/api/catalogo/por-codigo/", StringComparison.Ordinal))
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonFicha()));
            }

            if (peticion.Method.Method == "PUT" && ruta == $"/api/cuenta/fichas/{FichaId}/estado")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    JsonSerializer.Serialize(
                        new EstadoCuentaDto(true, true),
                        ContextoJson.Default.EstadoCuentaDto)));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
        });
        var contexto = Crear(api: servidor);
        await contexto.Vm.IniciarAsync();
        contexto.Vm.CodigoBusqueda = Codigo;
        await contexto.Vm.BuscarPorCodigoAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.CambiarEstadoEncontradaAsync(true, true);

        var put = Assert.Single(contexto.Api.Peticiones, p => p.Metodo == "PUT");
        Assert.Equal($"/api/cuenta/fichas/{FichaId}/estado", put.Ruta);
        Assert.Contains("\"tengo\":true", put.Cuerpo, StringComparison.Ordinal);
        Assert.Contains("\"leido\":true", put.Cuerpo, StringComparison.Ordinal);
        Assert.True(contexto.Vm.TengoEncontrada);
        Assert.True(contexto.Vm.LeidoEncontrada);
        Assert.Equal(MiColeccion.Guardado, contexto.Vm.MensajeEstado);
        Assert.False(contexto.Vm.HayErrorEstado);
        Assert.Contains(contexto.Api.Peticiones, p => p.Metodo == "GET" && p.Ruta == "/api/mi-coleccion");
    }

    [Fact]
    public async Task Cambiar_estado_con_404_muestra_error()
    {
        var servidor = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (peticion.Method.Method == "GET" && ruta == "/api/mi-coleccion")
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPaginaVacia()));
            }

            if (peticion.Method.Method == "GET" && ruta.StartsWith("/api/catalogo/por-codigo/", StringComparison.Ordinal))
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonFicha()));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound, "{}"));
        });
        var contexto = Crear(api: servidor);
        await contexto.Vm.IniciarAsync();
        contexto.Vm.CodigoBusqueda = Codigo;
        await contexto.Vm.BuscarPorCodigoAsync();

        await contexto.Vm.CambiarEstadoEncontradaAsync(false, true);

        Assert.Equal("La ficha ya no existe en el catálogo.", contexto.Vm.ErrorEstado);
        Assert.False(contexto.Vm.GuardandoEstado);
    }

    [Fact]
    public async Task Escanear_normaliza_el_codigo_y_busca()
    {
        var escaner = new EscanerFalso { Resultado = new ResultadoEscaneo("978-0-306-40615-7", null) };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.EscanearCodigoAsync();

        Assert.Equal(1, escaner.Llamadas);
        Assert.Equal(Codigo, contexto.Vm.CodigoBusqueda);
        var peticion = Assert.Single(contexto.Api.Peticiones);
        Assert.Equal($"/api/catalogo/por-codigo/{Codigo}", peticion.Ruta);
        Assert.True(contexto.Vm.HayFichaEncontrada);
    }

    [Fact]
    public async Task Escanear_codigo_invalido_muestra_el_error_de_validacion()
    {
        var escaner = new EscanerFalso { Resultado = new ResultadoEscaneo("abc", null) };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.EscanearCodigoAsync();

        Assert.Equal(1, escaner.Llamadas);
        Assert.Equal(Validacion.NormalizarCodigo("abc").Error, contexto.Vm.ErrorCodigo);
        Assert.DoesNotContain(contexto.Api.Peticiones, p => p.Ruta.Contains("por-codigo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Escaner_denegado_muestra_motivo_y_cae_a_entrada_manual()
    {
        var escaner = new EscanerFalso
        {
            Resultado = new ResultadoEscaneo(null, "Permiso de cámara denegado. Escribe el código a mano."),
        };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.EscanearCodigoAsync();

        Assert.Equal(1, escaner.Llamadas);
        Assert.Equal("Permiso de cámara denegado. Escribe el código a mano.", contexto.Vm.ErrorCodigo);
        Assert.Contains("mano", contexto.Vm.ErrorCodigo!, StringComparison.OrdinalIgnoreCase);
        Assert.False(contexto.Vm.HayFichaEncontrada);

        contexto.Vm.CodigoBusqueda = Codigo;
        await contexto.Vm.BuscarPorCodigoAsync();

        Assert.Null(contexto.Vm.ErrorCodigo);
        Assert.True(contexto.Vm.HayFichaEncontrada);
    }

    [Fact]
    public async Task Escaner_cancelado_no_muestra_error_ni_busca()
    {
        var escaner = new EscanerFalso { Resultado = new ResultadoEscaneo(null, null) };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        await contexto.Vm.EscanearCodigoAsync();

        Assert.Equal(1, escaner.Llamadas);
        Assert.False(contexto.Vm.HayErrorCodigo);
        Assert.Empty(contexto.Api.Peticiones);
    }

    [Fact]
    public async Task Escaner_con_fallo_tecnico_muestra_error()
    {
        var escaner = new EscanerFalso { Error = new InvalidOperationException("sin cámara") };
        var contexto = Crear(escaner: escaner);
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.EscanearCodigoAsync();

        Assert.True(contexto.Vm.HayErrorCodigo);
        Assert.Contains("mano", contexto.Vm.ErrorCodigo!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Un_401_durante_la_busqueda_caduca_la_sesion()
    {
        var api = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (ruta == "/api/mi-coleccion")
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPaginaVacia()));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.Unauthorized, "{}"));
        });
        var contexto = Crear(api: api);
        await contexto.Vm.IniciarAsync();
        contexto.Vm.CodigoBusqueda = Codigo;

        await contexto.Vm.BuscarPorCodigoAsync();

        Assert.False(contexto.Pagina.HaySesion);
        Assert.True(contexto.Vm.SinSesion);
    }
}
