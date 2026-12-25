using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class InicioBusquedaCodigoTests
{
    private const string Codigo = "9780306406157";

    private static readonly Guid FichaId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ObraId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ColeccionId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid SerieId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid TomoId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private sealed record Contexto(
        InicioViewModel Vm,
        ServidorFalso Api,
        SesionPagina Pagina,
        InteraccionFalsa Interaccion,
        EscanerFalso Escaner);

    private static string JsonPaginaVacia() =>
        JsonSerializer.Serialize(PaginaDeSeriesDto.Vacia, ContextoJson.Default.PaginaDeSeriesDto);

    private static string JsonFichaBiblioteca()
    {
        var ficha = new FichaBibliotecaDto(
            FichaId,
            ObraId,
            "Bleach",
            ColeccionId,
            "Bleach",
            "Glénat",
            1,
            "Normal",
            Codigo);
        var pagina = new PaginaDeFichasBibliotecaDto([ficha], 1, Listado.PorPagina, 1);
        return JsonSerializer.Serialize(pagina, ContextoJson.Default.PaginaDeFichasBibliotecaDto);
    }

    private static string JsonTomoPorCodigo() =>
        JsonSerializer.Serialize(
            new TomoPorCodigoDto(
                new TomoEncontradoDto(TomoId, Codigo, 1, "Normal"),
                new SerieResumenDto(SerieId, "Bleach", "Glénat")),
            ContextoJson.Default.TomoPorCodigoDto);

    private static ServidorFalso ApiDeInicio(
        int estadoTomo = 200,
        int estadoBiblioteca = 200) => new((peticion, _) =>
    {
        var ruta = peticion.RequestUri?.AbsolutePath ?? "/";

        if (peticion.Method.Method == "GET" && ruta == "/api/series")
        {
            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPaginaVacia()));
        }

        if (peticion.Method.Method == "GET" && ruta.StartsWith("/api/tomos/por-codigo/", StringComparison.Ordinal))
        {
            return Task.FromResult((HttpStatusCode)estadoTomo == HttpStatusCode.OK
                ? ServidorFalso.Respuesta(HttpStatusCode.OK, JsonTomoPorCodigo())
                : ServidorFalso.Respuesta((HttpStatusCode)estadoTomo, "{}"));
        }

        if (peticion.Method.Method == "GET" && ruta == "/api/biblioteca/fichas")
        {
            return Task.FromResult((HttpStatusCode)estadoBiblioteca == HttpStatusCode.OK
                ? ServidorFalso.Respuesta(HttpStatusCode.OK, JsonFichaBiblioteca())
                : ServidorFalso.Respuesta((HttpStatusCode)estadoBiblioteca, "{}"));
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
        Assert.Empty(contexto.Interaccion.SeriesAbiertas);
        Assert.Empty(contexto.Interaccion.BibliotecasAbiertas);
    }

    [Fact]
    public async Task Codigo_de_tomo_en_coleccion_abre_la_serie()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();

        contexto.Vm.CodigoBusqueda = "978-0-306-40615-7";
        await contexto.Vm.BuscarPorCodigoAsync();

        var peticion = Assert.Single(contexto.Api.Peticiones);
        Assert.Equal($"/api/tomos/por-codigo/{Codigo}", peticion.Ruta);
        Assert.Equal(SerieId, Assert.Single(contexto.Interaccion.SeriesAbiertas));
        Assert.Empty(contexto.Interaccion.BibliotecasAbiertas);
        Assert.DoesNotContain(contexto.Api.Peticiones, p => p.Ruta == "/api/biblioteca/fichas");
    }

    [Fact]
    public async Task Tomo_inexistente_con_ficha_en_biblioteca_abre_la_ficha()
    {
        var contexto = Crear(api: ApiDeInicio(estadoTomo: 404, estadoBiblioteca: 200));
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();
        contexto.Vm.CodigoBusqueda = Codigo;

        await contexto.Vm.BuscarPorCodigoAsync();

        var biblioteca = Assert.Single(
            contexto.Api.Peticiones,
            p => p.Ruta == "/api/biblioteca/fichas");
        Assert.Contains($"codigo={Codigo}", biblioteca.Consulta, StringComparison.Ordinal);
        var apertura = Assert.Single(contexto.Interaccion.BibliotecasAbiertas);
        Assert.Equal(FichaId, apertura.FichaId);
        Assert.Null(apertura.Codigo);
        Assert.False(apertura.Nueva);
        Assert.False(contexto.Vm.HayFaltaEnBiblioteca);
    }

    [Fact]
    public async Task Codigo_inexistente_en_ambos_avisa_y_permite_crear_ficha()
    {
        var contexto = Crear(api: ApiDeInicio(estadoTomo: 404, estadoBiblioteca: 404));
        await contexto.Vm.IniciarAsync();
        contexto.Api.Peticiones.Clear();
        contexto.Vm.CodigoBusqueda = Codigo;

        await contexto.Vm.BuscarPorCodigoAsync();

        Assert.True(contexto.Vm.HayFaltaEnBiblioteca);
        Assert.Equal(Biblioteca.FaltaEnBiblioteca(Codigo), contexto.Vm.MensajeFaltaBiblioteca);
        Assert.Equal(Codigo, contexto.Vm.CodigoFaltante);

        await contexto.Vm.AbrirBibliotecaNuevaAsync();

        var apertura = Assert.Single(contexto.Interaccion.BibliotecasAbiertas);
        Assert.Equal(Codigo, apertura.Codigo);
        Assert.True(apertura.Nueva);
        Assert.Null(apertura.FichaId);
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
        Assert.Equal($"/api/tomos/por-codigo/{Codigo}", peticion.Ruta);
        Assert.Equal(SerieId, Assert.Single(contexto.Interaccion.SeriesAbiertas));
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
        Assert.Empty(contexto.Interaccion.SeriesAbiertas);

        contexto.Vm.CodigoBusqueda = Codigo;
        await contexto.Vm.BuscarPorCodigoAsync();

        Assert.Null(contexto.Vm.ErrorCodigo);
        Assert.Equal(SerieId, Assert.Single(contexto.Interaccion.SeriesAbiertas));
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
            if (ruta == "/api/series")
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
