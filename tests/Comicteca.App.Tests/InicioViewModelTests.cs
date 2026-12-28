using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Comicteca.Client;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class InicioViewModelTests
{
    private static readonly Guid ObraUno = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ObraDos = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private sealed record Contexto(
        InicioViewModel Vm,
        ServidorFalso Api,
        AlmacenFalso Almacen,
        InteraccionFalsa Interaccion,
        RelojFalso Reloj);

    private static List<GrupoMiColeccionDto> Coleccion(int total = 2) =>
        Enumerable.Range(1, total)
            .Select(indice => new GrupoMiColeccionDto(
                indice == 1 ? ObraUno : indice == 2 ? ObraDos : Guid.NewGuid(),
                indice == 1 ? "Bleach" : indice == 2 ? "Akira" : $"Obra {indice:D2}",
                indice % 2 == 0 ? "Norma" : "Glénat",
                1,
                indice == 2 ? 1 : 0,
                2))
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

    private static PaginaDeMiColeccionDto Pagina(int total, Uri? uri)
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
        IEnumerable<GrupoMiColeccionDto> filtradas = todas;

        if (!string.IsNullOrWhiteSpace(editorial))
        {
            filtradas = filtradas.Where(grupo =>
                grupo.Editorial.Equals(editorial, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(texto))
        {
            filtradas = filtradas.Where(grupo =>
                grupo.Titulo.Contains(texto, StringComparison.OrdinalIgnoreCase) ||
                grupo.Editorial.Contains(texto, StringComparison.OrdinalIgnoreCase));
        }

        var lista = filtradas.ToList();
        var totalPaginas = Math.Max(1, (int)Math.Ceiling(lista.Count / (double)porPagina));
        var paginaActual = Math.Clamp(numeroPagina, 1, totalPaginas);
        var visibles = lista
            .Skip((paginaActual - 1) * porPagina)
            .Take(porPagina)
            .ToArray();

        return new PaginaDeMiColeccionDto(
            visibles,
            paginaActual,
            porPagina,
            lista.Count,
            todas.Sum(grupo => grupo.Tengo),
            todas.Sum(grupo => grupo.Leido),
            Listado.Editoriales(todas.Select(grupo => grupo.Editorial)).ToArray());
    }

    private static string JsonPagina(int total, Uri? uri = null) =>
        JsonSerializer.Serialize(Pagina(total, uri), ContextoJson.Default.PaginaDeMiColeccionDto);

    private static ServidorFalso ApiPorDefecto(int total = 2) => new((peticion, _) =>
    {
        var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
        HttpResponseMessage respuesta = peticion.Method.Method switch
        {
            "GET" when ruta == "/api/mi-coleccion" => ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonPagina(total, peticion.RequestUri)),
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

        if (conSesion)
        {
            almacen.Valores[ServicioSesion.ClaveAcceso] = "clave-local-de-prueba";
        }

        var sesion = new ServicioSesion(almacen);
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

        return new Contexto(vm, servidorApi, almacen, interaccion, reloj);
    }

    [Fact]
    public async Task Sin_sesion_no_llama_a_la_api_y_pide_entrar()
    {
        var contexto = Crear();

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.SinSesion);
        Assert.False(contexto.Vm.HaySesion);
        Assert.False(contexto.Vm.MostrarLista);
        Assert.DoesNotContain(contexto.Api.Peticiones, peticion => peticion.Ruta == "/api/mi-coleccion");
    }

    [Fact]
    public async Task Con_sesion_restaurada_carga_mi_coleccion()
    {
        var contexto = Crear(conSesion: true);

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.HaySesion);
        Assert.Equal("propietario", contexto.Vm.NombreCuenta);
        Assert.True(contexto.Vm.MostrarLista);
        Assert.Equal(2, contexto.Vm.GruposVisibles.Count);
        Assert.Equal("Bleach", contexto.Vm.GruposVisibles[0].Titulo);
        Assert.Equal("Glénat", contexto.Vm.GruposVisibles[0].Editorial);
        Assert.Contains("Tengo 1", contexto.Vm.GruposVisibles[0].Resumen, StringComparison.Ordinal);
        Assert.Equal("Tengo 1", contexto.Vm.GruposVisibles[0].TengoTxt);
        Assert.Equal("Leído 0", contexto.Vm.GruposVisibles[0].LeidoTxt);
        Assert.Equal("2 en catálogo", contexto.Vm.GruposVisibles[0].CatalogoTxt);
        Assert.True(contexto.Vm.GruposVisibles[0].TieneTengo);
        Assert.False(contexto.Vm.GruposVisibles[0].TieneLeido);
        Assert.False(contexto.Vm.GruposVisibles[0].SinMarcas);
        Assert.False(contexto.Vm.GruposVisibles[1].SinMarcas);
        Assert.True(contexto.Vm.GruposVisibles[1].TieneLeido);
        Assert.Equal("Leído 1", contexto.Vm.GruposVisibles[1].LeidoTxt);
        Assert.Equal("Tengo: 2 · Leído: 1", contexto.Vm.Resumen);
        Assert.Equal("Tengo: 2", contexto.Vm.ResumenTengo);
        Assert.Equal("Leído: 1", contexto.Vm.ResumenLeido);
        Assert.Null(contexto.Vm.Error);
    }

    [Fact]
    public void Un_grupo_sin_marcas_muestra_solo_el_catalogo()
    {
        var vista = new GrupoMiColeccionVista(new GrupoMiColeccionDto(
            ObraUno, "Bleach", "Glénat", 0, 0, 2));

        Assert.True(vista.SinMarcas);
        Assert.False(vista.TieneTengo);
        Assert.False(vista.TieneLeido);
        Assert.Equal("Sin marcas · 2 en catálogo", vista.Resumen);
        Assert.Equal("Sin marcas", vista.SinMarcasTxt);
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
        Assert.Equal(2, contexto.Vm.GruposVisibles.Count);
    }

    [Fact]
    public async Task Guardar_la_clave_local_abre_la_sesion_y_carga()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        contexto.Vm.Sesion.SolicitarClave();

        await contexto.Vm.Sesion.IniciarSesionAsync("clave-local");
        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.HaySesion);
        Assert.False(contexto.Vm.SinSesion);
        Assert.Equal("clave-local", contexto.Almacen.Valores[ServicioSesion.ClaveAcceso]);
        Assert.Equal(2, contexto.Vm.GruposVisibles.Count);
    }

    [Fact]
    public async Task Cancelar_el_formulario_de_clave_no_es_un_error()
    {
        var contexto = Crear();
        contexto.Vm.Sesion.SolicitarClave();

        await ((ComandoAsync)contexto.Vm.Sesion.CancelarClaveCommand).EjecutarAsync();

        Assert.Contains("cancelado", contexto.Vm.Sesion.AvisoSesion!, StringComparison.OrdinalIgnoreCase);
        Assert.False(contexto.Vm.Sesion.HayErrorSesion);
    }

    [Fact]
    public async Task Pagina_de_24_y_filtro_por_editorial_los_resuelve_la_api()
    {
        var contexto = Crear(conSesion: true, total: 30);
        await contexto.Vm.IniciarAsync();

        Assert.Equal(24, contexto.Vm.GruposVisibles.Count);
        Assert.Equal(2, contexto.Vm.TotalPaginas);
        Assert.Contains(Listado.TodasLasEditoriales, contexto.Vm.Editoriales);
        Assert.Contains("Glénat", contexto.Vm.Editoriales);

        await ((ComandoAsync)contexto.Vm.PaginaSiguienteCommand).EjecutarAsync();
        Assert.Equal(2, contexto.Vm.Pagina);
        Assert.Equal(6, contexto.Vm.GruposVisibles.Count);
        Assert.Contains("pagina=2", contexto.Api.Peticiones[^1].Consulta, StringComparison.Ordinal);

        contexto.Vm.EditorialFiltro = "Norma";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Equal(1, contexto.Vm.Pagina);
        Assert.Equal(15, contexto.Vm.GruposVisibles.Count);
        Assert.Contains("editorial=Norma", contexto.Api.Peticiones[^1].Consulta, StringComparison.Ordinal);

        contexto.Vm.Filtro = "obra 2";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Equal(1, contexto.Vm.Pagina);
        Assert.Equal(5, contexto.Vm.GruposVisibles.Count);
        var consulta = Uri.UnescapeDataString(contexto.Api.Peticiones[^1].Consulta);
        Assert.Contains("texto=obra 2", consulta, StringComparison.Ordinal);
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
        Assert.Equal(24, contexto.Vm.GruposVisibles.Count);
        Assert.False(contexto.Vm.PuedeIrAnterior);
        Assert.False(contexto.Vm.PuedeIrSiguiente);

        paginaDos.SetResult(ServidorFalso.Respuesta(
            HttpStatusCode.OK,
            JsonPagina(30, new Uri("http://prueba/api/mi-coleccion?pagina=2"))));
        await cambio;

        Assert.False(contexto.Vm.Actualizando);
        Assert.Equal(2, contexto.Vm.Pagina);
        Assert.Equal(6, contexto.Vm.GruposVisibles.Count);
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
        Assert.Single(contexto.Vm.GruposVisibles);

        contexto.Vm.Filtro = "glénat";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Single(contexto.Vm.GruposVisibles);

        contexto.Vm.Filtro = "no existe";
        await contexto.Vm.EsperarCargaAsync();
        Assert.Empty(contexto.Vm.GruposVisibles);
        Assert.Contains("Ninguna obra coincide", contexto.Vm.TextoVacio, StringComparison.Ordinal);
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

        Assert.Equal("Akira", Assert.Single(contexto.Vm.GruposVisibles).Titulo);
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
            PaginaDeMiColeccionDto pagina;
            if (!string.IsNullOrWhiteSpace(editorial))
            {
                normaBorrada = true;
                pagina = new PaginaDeMiColeccionDto([], 1, Listado.PorPagina, 0, 1, 0, ["Editorial X"]);
            }
            else
            {
                var grupoA = new GrupoMiColeccionDto(
                    Guid.NewGuid(),
                    "Obra A",
                    "Editorial X",
                    1,
                    0,
                    1);
                var grupos = normaBorrada
                    ? new[] { grupoA }
                    : new[]
                    {
                        grupoA,
                        new GrupoMiColeccionDto(Guid.NewGuid(), "Obra B", "Norma", 1, 0, 1),
                    };
                pagina = new PaginaDeMiColeccionDto(
                    grupos,
                    1,
                    Listado.PorPagina,
                    grupos.Length,
                    grupos.Length,
                    0,
                    Listado.Editoriales(grupos.Select(grupo => grupo.Editorial)).ToArray());
            }

            return Task.FromResult(ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonSerializer.Serialize(pagina, ContextoJson.Default.PaginaDeMiColeccionDto)));
        });
        var contexto = Crear(api: servidor, conSesion: true);
        await contexto.Vm.IniciarAsync();

        contexto.Vm.EditorialFiltro = "Norma";
        await contexto.Vm.EsperarCargaAsync();

        Assert.Equal(Listado.TodasLasEditoriales, contexto.Vm.EditorialFiltro);
        Assert.Equal(1, contexto.Vm.Pagina);
        Assert.Equal("Obra A", Assert.Single(contexto.Vm.GruposVisibles).Titulo);
        var ultima = contexto.Api.Peticiones[^1].Consulta;
        Assert.DoesNotContain("editorial=", ultima, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Una_coleccion_vacia_muestra_el_texto_sin_marcas()
    {
        var contexto = Crear(
            api: ServidorFalso.ConRespuesta(HttpStatusCode.OK, JsonPagina(0)),
            conSesion: true);

        await contexto.Vm.IniciarAsync();

        Assert.Empty(contexto.Vm.GruposVisibles);
        Assert.True(contexto.Vm.HayVacio);
        Assert.Equal(MiColeccion.Vacio, contexto.Vm.TextoVacio);
        Assert.Equal("Tengo: 0 · Leído: 0", contexto.Vm.Resumen);
    }

    [Fact]
    public async Task Hay_vacio_distingue_coleccion_con_obras_y_se_actualiza_al_cerrar_sesion()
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
    public async Task El_filtro_conserva_la_instancia_de_las_obras_que_siguen()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();
        var bleach = contexto.Vm.GruposVisibles[0];
        var akira = contexto.Vm.GruposVisibles[1];

        contexto.Vm.Filtro = "a";
        await contexto.Vm.EsperarCargaAsync();

        Assert.Collection(
            contexto.Vm.GruposVisibles,
            primera => Assert.Same(bleach, primera),
            segunda => Assert.Same(akira, segunda));

        contexto.Vm.Filtro = "glénat";
        await contexto.Vm.EsperarCargaAsync();

        Assert.Same(bleach, Assert.Single(contexto.Vm.GruposVisibles));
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
        Assert.Contains("No se pudo consultar tu colección", contexto.Vm.Error!, StringComparison.Ordinal);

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
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Contains("clave local no es válida", contexto.Vm.Sesion.ErrorSesion!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Cerrar_sesion_limpia_estado_y_almacen()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();

        await contexto.Vm.CerrarSesionAsync();

        Assert.False(contexto.Vm.HaySesion);
        Assert.True(contexto.Vm.SinSesion);
        Assert.Empty(contexto.Vm.GruposVisibles);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Equal("Tengo: 0 · Leído: 0", contexto.Vm.Resumen);
    }

    [Fact]
    public async Task Abrir_una_obra_usa_la_navegacion_del_detalle()
    {
        var contexto = Crear(conSesion: true);
        await contexto.Vm.IniciarAsync();

        await ((ComandoAsync)contexto.Vm.GruposVisibles[0].AbrirObraCommand).EjecutarAsync();

        var abierta = Assert.Single(contexto.Interaccion.ObrasAbiertas);
        Assert.Equal(ObraUno, abierta.ObraId);
        Assert.Equal("Glénat", abierta.Editorial);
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
        Assert.Contains("No se pudo consultar tu colección", contexto.Vm.Error!, StringComparison.Ordinal);
    }
}
