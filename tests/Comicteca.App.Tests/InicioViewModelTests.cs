using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Comicteca.Client;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class InicioViewModelTests
{
    private static readonly Guid SerieUno = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SerieDos = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private sealed record Contexto(
        InicioViewModel Vm,
        ServidorFalso Api,
        AutenticacionFalsa Autenticacion,
        AlmacenFalso Almacen,
        InteraccionFalsa Interaccion,
        RelojFalso Reloj);

    private static List<SerieDto> Coleccion(int total = 2) =>
        Enumerable.Range(1, total)
            .Select(indice => new SerieDto(
                indice == 1 ? SerieUno : indice == 2 ? SerieDos : Guid.NewGuid(),
                indice == 1 ? "Bleach" : indice == 2 ? "Akira" : $"Serie {indice:D2}",
                indice % 2 == 0 ? "Norma" : "Glénat",
                [1, 2],
                [new TomoDto(Guid.NewGuid(), 1, "Normal")]))
            .ToList();

    private static Dictionary<string, string> Parametros(Uri? uri)
    {
        var resultado = new Dictionary<string, string>(StringComparer.Ordinal);
        if (uri is null)
        {
            return resultado;
        }

        foreach (var parte in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var par = parte.Split('=', 2);
            resultado[Uri.UnescapeDataString(par[0])] = par.Length > 1
                ? Uri.UnescapeDataString(par[1].Replace('+', ' '))
                : string.Empty;
        }

        return resultado;
    }

    private static PaginaDeSeriesDto Pagina(int total, Uri? uri)
    {
        var parametros = Parametros(uri);
        var numeroPagina = int.TryParse(parametros.GetValueOrDefault("pagina"), out var pagina)
            ? pagina
            : 1;
        var porPagina = int.TryParse(parametros.GetValueOrDefault("porPagina"), out var tam)
            ? tam
            : Listado.PorPagina;
        var texto = parametros.GetValueOrDefault("texto");
        var editorial = parametros.GetValueOrDefault("editorial");

        var todas = Coleccion(total);
        IEnumerable<SerieDto> filtradas = todas;

        if (!string.IsNullOrWhiteSpace(editorial))
        {
            filtradas = filtradas.Where(serie =>
                serie.Editorial.Equals(editorial, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(texto))
        {
            filtradas = filtradas.Where(serie =>
                serie.Titulo.Contains(texto, StringComparison.OrdinalIgnoreCase) ||
                serie.Editorial.Contains(texto, StringComparison.OrdinalIgnoreCase));
        }

        var lista = filtradas.ToList();
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(lista.Count / (double)porPagina));
        var paginaActual = Math.Clamp(numeroPagina, 1, totalPaginas);
        var visibles = lista
            .Skip((paginaActual - 1) * porPagina)
            .Take(porPagina)
            .ToArray();

        return new PaginaDeSeriesDto(
            visibles,
            paginaActual,
            porPagina,
            lista.Count,
            todas.Count,
            todas.Sum(serie => serie.Total),
            Listado.Editoriales(todas.Select(serie => serie.Editorial)).ToArray());
    }

    private static string JsonPagina(int total, Uri? uri = null) =>
        JsonSerializer.Serialize(Pagina(total, uri), ContextoJson.Default.PaginaDeSeriesDto);

    private static ServidorFalso ApiPorDefecto(int total = 2) => new((peticion, _) =>
    {
        var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
        HttpResponseMessage respuesta = peticion.Method.Method switch
        {
            "GET" when ruta == "/api/series" => ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonPagina(total, peticion.RequestUri)),
            "POST" when ruta == "/api/series" => ServidorFalso.Respuesta(
                HttpStatusCode.Created,
                $$"""{ "id": "{{Guid.NewGuid()}}" }"""),
            _ => ServidorFalso.Respuesta(HttpStatusCode.NotFound),
        };

        return Task.FromResult(respuesta);
    });

    private static Contexto Crear(
        ServidorFalso? api = null,
        ServidorFalso? salud = null,
        bool conSesion = false,
        int total = 2)
    {
        var reloj = new RelojFalso(new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.Zero));
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa
        {
            Token = new TokenAcceso("token-de-prueba", reloj.Ahora.AddHours(1), "Cuenta de prueba"),
            Renovado = new TokenAcceso("token-renovado", reloj.Ahora.AddHours(1), "Cuenta de prueba"),
        };

        if (conSesion)
        {
            almacen.Valores[ServicioSesion.ClaveToken] = "token-de-prueba";
            almacen.Valores[ServicioSesion.ClaveCuenta] = "Cuenta de prueba";
            almacen.Valores[ServicioSesion.ClaveExpira] = reloj.Ahora.AddHours(1).ToString("O");
        }

        var sesion = new ServicioSesion(autenticacion, almacen, reloj);
        var servidorApi = api ?? ApiPorDefecto(total);
        var servidorSalud = salud ?? ServidorFalso.ConRespuesta(HttpStatusCode.OK, "Healthy");

        var cliente = new ClienteApi(new HttpClient(servidorApi)
        {
            BaseAddress = new Uri("https://api.example.test/"),
        });

        var comprobador = new ComprobadorDeSalud(
            new HttpClient(servidorSalud) { BaseAddress = new Uri("https://api.example.test/") },
            reloj);

        var vm = new InicioViewModel(cliente, new SesionPagina(sesion), comprobador, NullLogger<InicioViewModel>.Instance);
        var interaccion = new InteraccionFalsa();
        vm.Interaccion = interaccion;
        vm.Activar();

        return new Contexto(vm, servidorApi, autenticacion, almacen, interaccion, reloj);
    }

    [Fact]
    public async Task Sin_sesion_no_llama_a_la_api_y_pide_entrar()
    {
        var contexto = Crear();

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.SinSesion);
        Assert.False(contexto.Vm.HaySesion);
        Assert.False(contexto.Vm.MostrarLista);
        Assert.DoesNotContain(contexto.Api.Peticiones, peticion => peticion.Ruta == "/api/series");
    }

    [Fact]
    public async Task Con_sesion_restaurada_carga_la_coleccion()
    {
        var contexto = Crear(conSesion: true);

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.HaySesion);
        Assert.Equal("Cuenta de prueba", contexto.Vm.NombreCuenta);
        Assert.True(contexto.Vm.MostrarLista);
        Assert.Equal(2, contexto.Vm.SeriesVisibles.Count);
        Assert.Equal("2 series · 4 tomos", contexto.Vm.Resumen);
        Assert.Null(contexto.Vm.Error);
    }

    [Fact]
    public async Task Sin_salud_avisa_pero_deja_listar()
    {
        var contexto = Crear(
            salud: ServidorFalso.ConRespuesta(HttpStatusCode.ServiceUnavailable),
            conSesion: true);

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.HayAvisoConexion);
        Assert.Contains("503", contexto.Vm.AvisoConexion!, StringComparison.Ordinal);
        Assert.Equal(2, contexto.Vm.SeriesVisibles.Count);
    }

    [Fact]
    public async Task Iniciar_sesion_guarda_el_token_y_carga()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.IniciarSesionAsync();

        Assert.True(contexto.Vm.HaySesion);
        Assert.False(contexto.Vm.SinSesion);
        Assert.Equal("token-de-prueba", contexto.Almacen.Valores[ServicioSesion.ClaveToken]);
        Assert.Equal(2, contexto.Vm.SeriesVisibles.Count);
    }

    [Fact]
    public async Task Cancelar_el_login_no_es_un_error()
    {
        var contexto = Crear();
        contexto.Autenticacion.Cancelar = true;

        await contexto.Vm.IniciarSesionAsync();

        Assert.Contains("cancelado", contexto.Vm.Sesion.AvisoSesion!, StringComparison.OrdinalIgnoreCase);
        Assert.False(contexto.Vm.Sesion.HayErrorSesion);
    }

    [Fact]
    public async Task Alta_de_serie_valida_crea_y_recarga()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();
        contexto.Vm.TituloSerie = "Nueva";
        contexto.Vm.EditorialSerie = "Editorial";

        await contexto.Vm.CrearSerieAsync();

        var peticion = Assert.Single(contexto.Api.Peticiones, p => p.Metodo == "POST" && p.Ruta == "/api/series");
        Assert.Contains("\"titulo\":\"Nueva\"", peticion.Cuerpo, StringComparison.Ordinal);
        Assert.Contains("añadida", contexto.Vm.Aviso!, StringComparison.Ordinal);
        Assert.Equal(string.Empty, contexto.Vm.TituloSerie);
        Assert.Equal(string.Empty, contexto.Vm.EditorialSerie);
    }

    [Fact]
    public async Task Alta_duplicada_muestra_el_conflicto_de_la_api()
    {
        var contexto = Crear(
            api: new ServidorFalso((peticion, _) => Task.FromResult(
                peticion.Method == HttpMethod.Post
                    ? ServidorFalso.Respuesta(
                        HttpStatusCode.Conflict,
                        """{ "mensaje": "Ya existe una serie con ese título y editorial." }""")
                    : ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPagina(2, peticion.RequestUri)))),
            conSesion: true);
        await contexto.Vm.IniciarAsync();
        contexto.Vm.TituloSerie = "Bleach";
        contexto.Vm.EditorialSerie = "Glénat";

        await contexto.Vm.CrearSerieAsync();

        Assert.Equal("Ya existe una serie con ese título y editorial.", contexto.Vm.ErrorSerie);
    }

    [Fact]
    public async Task Alta_sin_titulo_no_llama_a_la_api()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.CrearSerieAsync();

        Assert.Equal("El título es obligatorio.", contexto.Vm.ErrorSerie);
        Assert.DoesNotContain(contexto.Api.Peticiones, peticion => peticion.Metodo == "POST");
    }

    [Fact]
    public async Task Un_fallo_de_red_al_crear_serie_se_muestra()
    {
        var contexto = Crear(
            api: new ServidorFalso((peticion, _) => peticion.Method == HttpMethod.Post
                ? throw new HttpRequestException("sin red")
                : Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, JsonPagina(2, peticion.RequestUri)))),
            conSesion: true);
        await contexto.Vm.IniciarAsync();
        contexto.Vm.TituloSerie = "Nueva";
        contexto.Vm.EditorialSerie = "Editorial";

        await contexto.Vm.CrearSerieAsync();

        Assert.Contains("No se pudo añadir la serie", contexto.Vm.ErrorSerie!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pagina_de_24_y_filtro_por_editorial_los_resuelve_la_api()
    {
        var contexto = Crear(conSesion: true, total: 30);
        await contexto.Vm.IniciarAsync();

        Assert.Equal(24, contexto.Vm.SeriesVisibles.Count);
        Assert.Equal(2, contexto.Vm.TotalPaginas);
        Assert.Contains(Listado.TodasLasEditoriales, contexto.Vm.Editoriales);
        Assert.Contains("Glénat", contexto.Vm.Editoriales);

        await ((ComandoAsync)contexto.Vm.PaginaSiguienteCommand).EjecutarAsync();
        Assert.Equal(2, contexto.Vm.Pagina);
        Assert.Equal(6, contexto.Vm.SeriesVisibles.Count);
        Assert.Contains("pagina=2", contexto.Api.Peticiones[^1].Consulta, StringComparison.Ordinal);

        contexto.Vm.EditorialFiltro = "Norma";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Equal(1, contexto.Vm.Pagina);
        Assert.Equal(15, contexto.Vm.SeriesVisibles.Count);
        Assert.Contains("editorial=Norma", contexto.Api.Peticiones[^1].Consulta, StringComparison.Ordinal);

        contexto.Vm.Filtro = "serie 2";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Equal(1, contexto.Vm.Pagina);
        Assert.Equal(5, contexto.Vm.SeriesVisibles.Count);
        var consulta = Uri.UnescapeDataString(contexto.Api.Peticiones[^1].Consulta);
        Assert.Contains("texto=serie 2", consulta, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cambiar_de_pagina_mantiene_la_actual_y_avisa_hasta_que_responde()
    {
        var paginaDosIniciada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var paginaDos = new TaskCompletionSource<HttpResponseMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var servidor = new ServidorFalso(async (peticion, _) =>
        {
            if (Parametros(peticion.RequestUri).GetValueOrDefault("pagina") == "2")
            {
                paginaDosIniciada.TrySetResult();
                return await paginaDos.Task;
            }

            return ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonPagina(30, peticion.RequestUri));
        });
        var contexto = Crear(api: servidor, conSesion: true, total: 30);
        await contexto.Vm.IniciarAsync();

        var cambio = ((ComandoAsync)contexto.Vm.PaginaSiguienteCommand).EjecutarAsync();
        await paginaDosIniciada.Task;

        Assert.True(contexto.Vm.Actualizando);
        Assert.Equal(1, contexto.Vm.Pagina);
        Assert.Equal(24, contexto.Vm.SeriesVisibles.Count);
        Assert.False(contexto.Vm.PuedeIrAnterior);
        Assert.False(contexto.Vm.PuedeIrSiguiente);

        paginaDos.SetResult(ServidorFalso.Respuesta(
            HttpStatusCode.OK,
            JsonPagina(30, new Uri("http://prueba/api/series?pagina=2"))));
        await cambio;

        Assert.False(contexto.Vm.Actualizando);
        Assert.Equal(2, contexto.Vm.Pagina);
        Assert.Equal(6, contexto.Vm.SeriesVisibles.Count);
        Assert.True(contexto.Vm.PuedeIrAnterior);
        Assert.False(contexto.Vm.PuedeIrSiguiente);
    }

    [Fact]
    public async Task El_filtro_busca_por_titulo_y_editorial()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();

        contexto.Vm.Filtro = "akira";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Single(contexto.Vm.SeriesVisibles);

        contexto.Vm.Filtro = "glénat";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Single(contexto.Vm.SeriesVisibles);

        contexto.Vm.Filtro = "no existe";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Empty(contexto.Vm.SeriesVisibles);
        Assert.Contains("Ninguna serie coincide", contexto.Vm.TextoVacio, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_busqueda_nueva_cancela_la_anterior()
    {
        var primeraIniciada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var primera = new TaskCompletionSource<HttpResponseMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var servidor = new ServidorFalso(async (peticion, ct) =>
        {
            var parametros = Parametros(peticion.RequestUri);
            if (parametros.GetValueOrDefault("texto") == "primera")
            {
                using var registro = ct.Register(() => primera.TrySetCanceled(ct));
                primeraIniciada.TrySetResult();
                return await primera.Task;
            }

            return ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonPagina(2, peticion.RequestUri));
        });
        var contexto = Crear(api: servidor, conSesion: true);
        await contexto.Vm.IniciarAsync();

        contexto.Vm.Filtro = "primera";
        await primeraIniciada.Task;

        contexto.Vm.Filtro = "akira";
        await contexto.Vm.EsperarCargaAsync();

        Assert.Equal("Akira", Assert.Single(contexto.Vm.SeriesVisibles).Titulo);
        Assert.True(primera.Task.IsCanceled);
    }

    [Fact]
    public async Task Si_desaparece_la_editorial_filtrada_vuelve_a_pedir_sin_filtro()
    {
        var normaBorrada = false;
        var servidor = new ServidorFalso((peticion, _) =>
        {
            var parametros = Parametros(peticion.RequestUri);
            var editorial = parametros.GetValueOrDefault("editorial");
            PaginaDeSeriesDto pagina;
            if (!string.IsNullOrWhiteSpace(editorial))
            {
                normaBorrada = true;
                pagina = new PaginaDeSeriesDto([], 1, Listado.PorPagina, 0, 1, 1, ["Editorial X"]);
            }
            else
            {
                var serieA = new SerieDto(
                    Guid.NewGuid(),
                    "Serie A",
                    "Editorial X",
                    [1],
                    [new TomoDto(Guid.NewGuid(), 1, "Rústica")]);
                var series = normaBorrada
                    ? new[] { serieA }
                    : new[]
                    {
                        serieA,
                        new SerieDto(
                            Guid.NewGuid(),
                            "Serie B",
                            "Norma",
                            [1],
                            [new TomoDto(Guid.NewGuid(), 1, "Rústica")]),
                    };
                pagina = new PaginaDeSeriesDto(
                    series,
                    1,
                    Listado.PorPagina,
                    series.Length,
                    series.Length,
                    series.Length,
                    Listado.Editoriales(series.Select(serie => serie.Editorial)).ToArray());
            }

            return Task.FromResult(ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonSerializer.Serialize(pagina, ContextoJson.Default.PaginaDeSeriesDto)));
        });
        var contexto = Crear(api: servidor, conSesion: true);
        await contexto.Vm.IniciarAsync();

        contexto.Vm.EditorialFiltro = "Norma";
        await contexto.Vm.EsperarCargaAsync();

        Assert.Equal(Listado.TodasLasEditoriales, contexto.Vm.EditorialFiltro);
        Assert.Equal(1, contexto.Vm.Pagina);
        Assert.Equal("Serie A", Assert.Single(contexto.Vm.SeriesVisibles).Titulo);
        var ultima = contexto.Api.Peticiones[^1].Consulta;
        Assert.DoesNotContain("editorial=", ultima, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_coleccion_vacia_muestra_el_texto_sin_series()
    {
        var contexto = Crear(
            api: ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonPagina(0)),
            conSesion: true);

        await contexto.Vm.IniciarAsync();

        Assert.Empty(contexto.Vm.SeriesVisibles);
        Assert.True(contexto.Vm.HayVacio);
        Assert.Equal("No hay series todavía.", contexto.Vm.TextoVacio);
        Assert.Equal("0 series · 0 tomos", contexto.Vm.Resumen);
    }

    [Fact]
    public async Task Hay_vacio_distingue_coleccion_con_series_y_se_actualiza_al_cerrar_sesion()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();
        Assert.False(contexto.Vm.HayVacio);

        var cambios = new List<string?>();
        contexto.Vm.PropertyChanged += (_, evento) => cambios.Add(evento.PropertyName);

        await contexto.Vm.CerrarSesionAsync();

        Assert.True(contexto.Vm.HayVacio);
        Assert.Contains(nameof(InicioViewModel.HayVacio), cambios);
    }

    [Fact]
    public async Task El_filtro_conserva_la_instancia_de_las_series_que_siguen()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();
        var bleach = contexto.Vm.SeriesVisibles[0];
        var akira = contexto.Vm.SeriesVisibles[1];

        contexto.Vm.Filtro = "a";
        await contexto.Vm.EsperarCargaAsync();

        Assert.Collection(
            contexto.Vm.SeriesVisibles,
            primera => Assert.Same(bleach, primera),
            segunda => Assert.Same(akira, segunda));

        contexto.Vm.Filtro = "glénat";
        await contexto.Vm.EsperarCargaAsync();

        Assert.Same(bleach, Assert.Single(contexto.Vm.SeriesVisibles));
    }

    [Fact]
    public async Task Un_error_de_carga_se_muestra_y_se_puede_reintentar()
    {
        var contexto = Crear(
            api: ServidorFalso.ConRespuesta(HttpStatusCode.InternalServerError),
            conSesion: true);

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.HayError);
        Assert.False(contexto.Vm.MostrarLista);
        Assert.Contains("No se pudo cargar", contexto.Vm.Error!, StringComparison.Ordinal);

        await ((ComandoAsync)contexto.Vm.ReintentarCommand).EjecutarAsync();
        Assert.True(contexto.Vm.HayError);
    }

    [Fact]
    public async Task Una_sesion_caducada_limpia_el_almacen_y_pide_entrar()
    {
        var contexto = Crear(
            api: ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized),
            conSesion: true);

        await contexto.Vm.IniciarAsync();

        Assert.False(contexto.Vm.HaySesion);
        Assert.True(contexto.Vm.SinSesion);
        Assert.True(contexto.Autenticacion.CerrarLlamado);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Contains("caducado", contexto.Vm.Sesion.ErrorSesion!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cerrar_sesion_limpia_estado_y_almacen()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.CerrarSesionAsync();

        Assert.False(contexto.Vm.HaySesion);
        Assert.True(contexto.Vm.SinSesion);
        Assert.Empty(contexto.Vm.SeriesVisibles);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Equal("0 series · 0 tomos", contexto.Vm.Resumen);
    }

    [Fact]
    public async Task Abrir_una_serie_usa_la_navegacion_del_detalle()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.AbrirDetalleAsync(contexto.Vm.SeriesVisibles[0]);

        Assert.Equal(SerieUno, Assert.Single(contexto.Interaccion.SeriesAbiertas));
    }

    [Fact]
    public async Task La_cancelacion_del_arranque_se_propaga()
    {
        var contexto = Crear(conSesion: true);
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => contexto.Vm.IniciarAsync(cancelacion.Token));
    }

    [Fact]
    public async Task Un_error_inesperado_al_cargar_se_muestra()
    {
        var contexto = Crear(
            api: new ServidorFalso((_, _) => throw new InvalidOperationException("fallo")),
            conSesion: true);

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.HayError);
        Assert.Contains("No se pudo cargar", contexto.Vm.Error!, StringComparison.Ordinal);
    }
}
