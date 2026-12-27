using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Comicteca.Client;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class ObraViewModelTests
{
    private static readonly Guid ObraId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid FichaUno = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid FichaDos = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ColeccionId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private sealed record Contexto(
        ObraViewModel Vm,
        ServidorFalso Api,
        InteraccionFalsa Interaccion,
        AlmacenFalso Almacen,
        AutenticacionFalsa Autenticacion);

    private static FichaConEstadoDto Ficha(Guid? id = null, int? numero = 1, bool tengo = true, bool leido = false) =>
        new(
            id ?? FichaUno,
            ObraId,
            "Bleach",
            ColeccionId,
            "Bleach",
            "Glénat",
            numero,
            "Normal",
            "9780306406157",
            tengo,
            leido);

    private static ObraMiColeccionDto Obra(params FichaConEstadoDto[]? fichas) =>
        new(
            ObraId,
            "Bleach",
            ColeccionId,
            "Bleach",
            "Glénat",
            fichas is { Length: > 0 } ? fichas : [Ficha(), Ficha(FichaDos, 2, false, false)]);

    private static string JsonObra(ObraMiColeccionDto? obra = null) =>
        JsonSerializer.Serialize(obra ?? Obra(), ContextoJson.Default.ObraMiColeccionDto);

    private static ServidorFalso ApiPorDefecto() => new((peticion, _) =>
    {
        var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
        HttpResponseMessage respuesta = peticion.Method.Method switch
        {
            "GET" when ruta == $"/api/mi-coleccion/{ObraId}" => ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonObra()),
            "PUT" when ruta.StartsWith("/api/cuenta/fichas/", StringComparison.Ordinal) =>
                ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    """{ "tengo": true, "leido": true }"""),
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

        var vm = new ObraViewModel(cliente, new SesionPagina(sesion), NullLogger<ObraViewModel>.Instance);
        var interaccion = new InteraccionFalsa();
        vm.Interaccion = interaccion;
        vm.Activar();
        return new Contexto(vm, servidor, interaccion, almacen, autenticacion);
    }

    [Fact]
    public async Task Carga_la_obra_con_todas_las_fichas_y_sus_estados()
    {
        var contexto = Crear();

        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        Assert.True(contexto.Vm.HayObra);
        Assert.True(contexto.Vm.MostrarDetalle);
        Assert.Equal("Bleach", contexto.Vm.Titulo);
        Assert.Contains("Glénat · Bleach · 2 fichas", contexto.Vm.Resumen, StringComparison.Ordinal);
        Assert.Equal(2, contexto.Vm.Fichas.Count);
        Assert.Equal("Tomo 1 · Normal", contexto.Vm.Fichas[0].Etiqueta);
        Assert.True(contexto.Vm.Fichas[0].Tengo);
        Assert.False(contexto.Vm.Fichas[0].Leido);
        Assert.False(contexto.Vm.Fichas[1].Tengo);
        var peticion = Assert.Single(contexto.Api.Peticiones);
        Assert.Equal($"/api/mi-coleccion/{ObraId}", peticion.Ruta);
        Assert.Contains("editorial=Gl%C3%A9nat", peticion.Consulta, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Obra_inexistente_muestra_no_existe()
    {
        var contexto = Crear(ServidorFalso.ConRespuesta(HttpStatusCode.NotFound, "{}"));

        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        Assert.True(contexto.Vm.NoExiste);
        Assert.True(contexto.Vm.HayNoExiste);
        Assert.False(contexto.Vm.HayObra);
        Assert.Empty(contexto.Vm.Fichas);
        Assert.False(contexto.Vm.HayError);
    }

    [Fact]
    public async Task Sin_editorial_avisa_sin_llamar_a_la_api()
    {
        var contexto = Crear();

        await contexto.Vm.IniciarAsync(ObraId, "  ");

        Assert.Equal("Falta la editorial de la obra.", contexto.Vm.Error);
        Assert.True(contexto.Vm.HayError);
        Assert.Empty(contexto.Api.Peticiones);
    }

    [Fact]
    public async Task Cambiar_tengo_y_leido_envia_put_independiente()
    {
        var servidor = new ServidorFalso((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (peticion.Method.Method == "GET")
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonObra()));
            }

            if (peticion.Method.Method == "PUT" && ruta == $"/api/cuenta/fichas/{FichaUno}/estado")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    """{ "tengo": true, "leido": true }"""));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
        });
        var contexto = Crear(api: servidor);
        await contexto.Vm.IniciarAsync(ObraId, "Glénat");
        var ficha = contexto.Vm.Fichas[0];
        contexto.Api.Peticiones.Clear();

        await ((ComandoAsync)ficha.CambiarLeidoCommand).EjecutarAsync();

        var put = Assert.Single(contexto.Api.Peticiones, p => p.Metodo == "PUT");
        Assert.Equal($"/api/cuenta/fichas/{FichaUno}/estado", put.Ruta);
        Assert.Equal("""{"tengo":true,"leido":true}""", put.Cuerpo);
        Assert.True(ficha.Tengo);
        Assert.True(ficha.Leido);
        Assert.Equal(MiColeccion.Guardado, contexto.Vm.Mensaje);
        Assert.False(contexto.Vm.Operando);
        Assert.True(contexto.Vm.PuedeOperar);
    }

    [Fact]
    public async Task Quitar_tengo_conserva_leido()
    {
        var servidor = new ServidorFalso((peticion, _) =>
        {
            if (peticion.Method.Method == "GET")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    JsonObra(Obra(Ficha(tengo: true, leido: true)))));
            }

            return Task.FromResult(ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                """{ "tengo": false, "leido": true }"""));
        });
        var contexto = Crear(api: servidor);
        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        await ((ComandoAsync)contexto.Vm.Fichas[0].CambiarTengoCommand).EjecutarAsync();

        var put = Assert.Single(contexto.Api.Peticiones, p => p.Metodo == "PUT");
        Assert.Equal("""{"tengo":false,"leido":true}""", put.Cuerpo);
        Assert.False(contexto.Vm.Fichas[0].Tengo);
        Assert.True(contexto.Vm.Fichas[0].Leido);
    }

    [Fact]
    public async Task Un_404_al_cambiar_estado_muestra_el_mensaje()
    {
        var servidor = new ServidorFalso((peticion, _) =>
        {
            if (peticion.Method.Method == "GET")
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonObra()));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound, "{}"));
        });
        var contexto = Crear(api: servidor);
        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        await contexto.Vm.CambiarEstadoAsync(contexto.Vm.Fichas[0], false, false);

        Assert.Equal("La ficha ya no existe en el catálogo.", contexto.Vm.ErrorAccion);
        Assert.True(contexto.Vm.HayErrorAccion);
        Assert.True(contexto.Vm.Fichas[0].Tengo);
    }

    [Fact]
    public async Task Un_error_inesperado_al_cambiar_estado_se_muestra()
    {
        var servidor = new ServidorFalso((peticion, _) =>
        {
            if (peticion.Method.Method == "GET")
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonObra()));
            }

            throw new InvalidOperationException("fallo");
        });
        var contexto = Crear(api: servidor);
        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        await contexto.Vm.CambiarEstadoAsync(contexto.Vm.Fichas[0], false, false);

        Assert.Equal(MiColeccion.ErrorEstado, contexto.Vm.ErrorAccion);
    }

    [Fact]
    public async Task Una_sesion_caducada_limpia_y_avisa()
    {
        var contexto = Crear(ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized));

        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        Assert.True(contexto.Vm.SinSesion);
        Assert.Contains("caducado", contexto.Vm.Sesion.ErrorSesion!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_error_inesperado_al_cargar_se_muestra()
    {
        var contexto = Crear(new ServidorFalso((_, _) => throw new InvalidOperationException("fallo")));

        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        Assert.True(contexto.Vm.HayError);
        Assert.Contains("No se pudo abrir la obra", contexto.Vm.Error!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Terminar_la_carga_notifica_puede_operar_y_habilita_los_botones()
    {
        var respuesta = new TaskCompletionSource<HttpResponseMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var contexto = Crear(new ServidorFalso((_, _) => respuesta.Task));
        var cambios = new List<string?>();
        contexto.Vm.PropertyChanged += (_, evento) => cambios.Add(evento.PropertyName);

        var carga = contexto.Vm.IniciarAsync(ObraId, "Glénat");

        Assert.True(contexto.Vm.Cargando);
        Assert.False(contexto.Vm.PuedeOperar);

        respuesta.SetResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonObra()));
        await carga;

        Assert.False(contexto.Vm.Cargando);
        Assert.True(contexto.Vm.PuedeOperar);
        Assert.True(contexto.Vm.Fichas[0].CambiarTengoCommand.CanExecute(null));
        Assert.Contains(nameof(ObraViewModel.PuedeOperar), cambios);
    }

    [Fact]
    public async Task Reintentar_tras_error_vuelve_a_cargar()
    {
        var fallar = true;
        var servidor = new ServidorFalso((peticion, _) =>
        {
            if (peticion.Method.Method == "GET")
            {
                if (fallar)
                {
                    throw new InvalidOperationException("fallo");
                }

                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonObra()));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
        });
        var contexto = Crear(api: servidor);
        await contexto.Vm.IniciarAsync(ObraId, "Glénat");
        Assert.True(contexto.Vm.HayError);

        fallar = false;
        await ((ComandoAsync)contexto.Vm.ReintentarCommand).EjecutarAsync();

        Assert.False(contexto.Vm.HayError);
        Assert.True(contexto.Vm.HayObra);
        Assert.Equal(2, contexto.Vm.Fichas.Count);
    }

    [Fact]
    public async Task Cerrar_sesion_desde_el_detalle_limpia_y_vuelve()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        await contexto.Vm.Sesion.CerrarSesionAsync();

        Assert.False(contexto.Vm.HayObra);
        Assert.Empty(contexto.Vm.Fichas);
        Assert.True(contexto.Vm.SinSesion);
        Assert.Equal(1, contexto.Interaccion.VecesVolver);
    }

    [Fact]
    public async Task Una_pantalla_desactivada_deja_de_escuchar_la_sesion()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync(ObraId, "Glénat");
        contexto.Vm.Desactivar();

        await contexto.Vm.Sesion.CerrarSesionAsync();

        Assert.True(contexto.Vm.HayObra);
        Assert.Equal(0, contexto.Interaccion.VecesVolver);
    }

    [Fact]
    public async Task Un_tomo_unico_muestra_la_edicion_en_el_resumen()
    {
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            JsonObra(Obra(Ficha(numero: null))));
        var contexto = Crear(api: servidor);

        await contexto.Vm.IniciarAsync(ObraId, "Glénat");

        Assert.Contains("1 ficha", contexto.Vm.Resumen, StringComparison.Ordinal);
        Assert.Contains("Normal", contexto.Vm.Resumen, StringComparison.Ordinal);
    }
}
