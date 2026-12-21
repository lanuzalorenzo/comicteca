using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Comicteca.Client;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class SerieViewModelTests
{
    private static readonly Guid SerieId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TomoId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private sealed record Contexto(
        SerieViewModel Vm,
        ServidorFalso Api,
        InteraccionFalsa Interaccion,
        AlmacenFalso Almacen,
        AutenticacionFalsa Autenticacion);

    private static SerieDto SerieDePrueba() => new(
        SerieId,
        "Bleach",
        "Glénat",
        [1],
        [new TomoDto(TomoId, 1, "Normal")]);

    private static string JsonSerie()
    {
        SerieDto[] series =
        [
            SerieDePrueba(),
            new(Guid.NewGuid(), "Akira", "Norma", [], []),
        ];
        var pagina = new PaginaDeSeriesDto(
            series,
            1,
            Listado.TamanoPagina,
            series.Length,
            series.Length,
            series.Sum(serie => serie.Total),
            ["Glénat", "Norma"]);
        return JsonSerializer.Serialize(pagina, ContextoJson.Default.PaginaDeSeriesDto);
    }

    private static string JsonUnaSerie() =>
        JsonSerializer.Serialize(SerieDePrueba(), ContextoJson.Default.SerieDto);

    private static ServidorFalso ApiPorDefecto() => new((peticion, _) =>
    {
        var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
        HttpResponseMessage respuesta = peticion.Method.Method switch
        {
            "GET" when ruta == "/api/series" => ServidorFalso.Respuesta(HttpStatusCode.OK, JsonSerie()),
            "GET" when ruta == $"/api/series/{SerieId}" => ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonSerializer.Serialize(SerieDePrueba(), ContextoJson.Default.SerieDto)),
            "POST" when ruta.EndsWith("/tomos", StringComparison.Ordinal) => ServidorFalso.Respuesta(
                HttpStatusCode.Created,
                $$"""{ "id": "{{Guid.NewGuid()}}" }"""),
            "DELETE" => ServidorFalso.Respuesta(HttpStatusCode.NoContent),
            _ => ServidorFalso.Respuesta(HttpStatusCode.NotFound),
        };

        return Task.FromResult(respuesta);
    });

    private static Contexto Crear(ServidorFalso? api = null, bool conSesion = true)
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
        var servidor = api ?? ApiPorDefecto();
        var cliente = new ClienteApi(new HttpClient(servidor)
        {
            BaseAddress = new Uri("https://api.example.test/"),
        });

        var vm = new SerieViewModel(cliente, new SesionPagina(sesion), NullLogger<SerieViewModel>.Instance);
        var interaccion = new InteraccionFalsa();
        vm.Interaccion = interaccion;
        vm.Activar();
        return new Contexto(vm, servidor, interaccion, almacen, autenticacion);
    }

    [Fact]
    public async Task Carga_la_serie_y_sus_tomos()
    {
        var contexto = Crear();

        await contexto.Vm.IniciarAsync(SerieId);

        Assert.True(contexto.Vm.HaySerie);
        Assert.Equal("Bleach", contexto.Vm.Titulo);
        Assert.Equal("Glénat", contexto.Vm.Editorial);
        Assert.Equal("1 tomo", contexto.Vm.Resumen);
        Assert.Single(contexto.Vm.Tomos);
    }

    [Fact]
    public async Task Una_serie_que_no_existe_se_avisa()
    {
        var contexto = Crear();

        await contexto.Vm.IniciarAsync(Guid.NewGuid());

        Assert.False(contexto.Vm.HaySerie);
        Assert.True(contexto.Vm.NoExiste);
        Assert.True(contexto.Vm.HayNoExiste);
    }

    [Fact]
    public async Task Un_error_de_carga_se_muestra()
    {
        var contexto = Crear(ServidorFalso.ConRespuesta(HttpStatusCode.InternalServerError));

        await contexto.Vm.IniciarAsync(SerieId);

        Assert.True(contexto.Vm.HayError);
        Assert.Contains("No se pudo cargar la serie", contexto.Vm.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Alta_de_tomo_valida_crea_y_recarga()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync(SerieId);
        contexto.Vm.NumeroTomo = "3";
        contexto.Vm.EdicionTomo = "Deluxe";

        await contexto.Vm.AgregarTomoAsync();

        var peticion = Assert.Single(contexto.Api.Peticiones, p => p.Metodo == "POST");
        Assert.Contains("\"numero\":3", peticion.Cuerpo, StringComparison.Ordinal);
        Assert.Contains("\"edicion\":\"Deluxe\"", peticion.Cuerpo, StringComparison.Ordinal);
        Assert.Equal("Tomo 3 añadido.", contexto.Vm.Mensaje);
        Assert.Equal(string.Empty, contexto.Vm.NumeroTomo);
    }

    [Fact]
    public async Task Alta_de_tomo_con_numero_invalido_no_llama_a_la_api()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync(SerieId);
        contexto.Vm.NumeroTomo = "0";

        await contexto.Vm.AgregarTomoAsync();

        Assert.Equal("El número de tomo debe ser positivo.", contexto.Vm.ErrorTomo);
        Assert.DoesNotContain(contexto.Api.Peticiones, peticion => peticion.Metodo == "POST");
    }

    [Fact]
    public async Task Alta_de_tomo_sobre_serie_borrada_avisa()
    {
        var contexto = Crear(new ServidorFalso((peticion, _) => Task.FromResult(
            peticion.Method == HttpMethod.Post
                ? ServidorFalso.Respuesta(HttpStatusCode.NotFound)
                : ServidorFalso.Respuesta(HttpStatusCode.OK, JsonUnaSerie()))));
        await contexto.Vm.IniciarAsync(SerieId);

        await contexto.Vm.AgregarTomoAsync();

        Assert.Equal("La serie ya no existe. Vuelve a la colección.", contexto.Vm.ErrorTomo);
    }

    [Fact]
    public async Task Baja_de_tomo_pide_confirmacion_y_borra()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync(SerieId);
        var tomo = contexto.Vm.Tomos[0];

        contexto.Interaccion.Confirmar = false;
        await contexto.Vm.BorrarTomoAsync(tomo);
        Assert.DoesNotContain(contexto.Api.Peticiones, peticion => peticion.Metodo == "DELETE");

        contexto.Interaccion.Confirmar = true;
        await contexto.Vm.BorrarTomoAsync(tomo);

        Assert.Contains(contexto.Api.Peticiones, peticion =>
            peticion.Metodo == "DELETE" && peticion.Ruta == $"/api/series/{SerieId}/tomos/{TomoId}");
        Assert.Equal("Tomo 1 · Normal borrado.", contexto.Vm.Mensaje);
    }

    [Fact]
    public async Task Baja_de_tomo_que_ya_no_existe_avisa()
    {
        var contexto = Crear(new ServidorFalso((peticion, _) => Task.FromResult(
            peticion.Method == HttpMethod.Delete
                ? ServidorFalso.Respuesta(HttpStatusCode.NotFound)
                : ServidorFalso.Respuesta(HttpStatusCode.OK, JsonUnaSerie()))));
        await contexto.Vm.IniciarAsync(SerieId);

        await contexto.Vm.BorrarTomoAsync(contexto.Vm.Tomos[0]);

        Assert.Contains("ya no existe", contexto.Vm.ErrorAccion!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Baja_de_serie_confirma_borra_y_vuelve()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync(SerieId);

        await contexto.Vm.BorrarSerieAsync();

        Assert.Contains(contexto.Api.Peticiones, peticion =>
            peticion.Metodo == "DELETE" && peticion.Ruta == $"/api/series/{SerieId}");
        Assert.Equal(1, contexto.Interaccion.VecesVolver);
    }

    [Fact]
    public async Task Baja_de_serie_cancelada_no_borra()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync(SerieId);
        contexto.Interaccion.Confirmar = false;

        await contexto.Vm.BorrarSerieAsync();

        Assert.DoesNotContain(contexto.Api.Peticiones, peticion => peticion.Metodo == "DELETE");
        Assert.Equal(0, contexto.Interaccion.VecesVolver);
    }

    [Fact]
    public async Task Baja_de_serie_que_ya_no_existe_avisa()
    {
        var contexto = Crear(new ServidorFalso((peticion, _) => Task.FromResult(
            peticion.Method == HttpMethod.Delete
                ? ServidorFalso.Respuesta(HttpStatusCode.NotFound)
                : ServidorFalso.Respuesta(HttpStatusCode.OK, JsonUnaSerie()))));
        await contexto.Vm.IniciarAsync(SerieId);

        await contexto.Vm.BorrarSerieAsync();

        Assert.Equal("La serie ya no existe.", contexto.Vm.ErrorAccion);
        Assert.Equal(0, contexto.Interaccion.VecesVolver);
    }

    [Fact]
    public async Task Una_sesion_caducada_limpia_y_avisa()
    {
        var contexto = Crear(ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized));

        await contexto.Vm.IniciarAsync(SerieId);

        Assert.True(contexto.Vm.SinSesion);
        Assert.Contains("caducado", contexto.Vm.Sesion.ErrorSesion!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_error_inesperado_al_cargar_se_muestra()
    {
        var contexto = Crear(new ServidorFalso((_, _) => throw new InvalidOperationException("fallo")));

        await contexto.Vm.IniciarAsync(SerieId);

        Assert.True(contexto.Vm.HayError);
        Assert.Contains("No se pudo cargar la serie", contexto.Vm.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_fallo_de_red_al_agregar_tomo_se_muestra()
    {
        var contexto = Crear(new ServidorFalso((peticion, _) => peticion.Method == HttpMethod.Post
            ? throw new HttpRequestException("sin red")
            : Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonUnaSerie()))));
        await contexto.Vm.IniciarAsync(SerieId);

        await contexto.Vm.AgregarTomoAsync();

        Assert.Contains("No se pudo añadir el tomo", contexto.Vm.ErrorTomo!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Baja_de_tomo_cancelada_no_borra()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync(SerieId);
        contexto.Interaccion.Confirmar = false;

        await contexto.Vm.BorrarTomoAsync(contexto.Vm.Tomos[0]);

        Assert.DoesNotContain(contexto.Api.Peticiones, peticion => peticion.Metodo == "DELETE");
    }

    [Fact]
    public async Task Un_error_inesperado_al_borrar_la_serie_se_muestra()
    {
        var contexto = Crear(new ServidorFalso((peticion, _) => peticion.Method == HttpMethod.Delete
            ? throw new InvalidOperationException("fallo")
            : Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonUnaSerie()))));
        await contexto.Vm.IniciarAsync(SerieId);

        await contexto.Vm.BorrarSerieAsync();

        Assert.Contains("No se pudo borrar la serie", contexto.Vm.ErrorAccion!, StringComparison.Ordinal);
    }
}
