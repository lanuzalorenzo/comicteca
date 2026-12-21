using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

/// <summary>
/// El estado de sesión es uno solo para el listado y el detalle. Antes cada
/// ViewModel construía su propio <see cref="SesionPagina"/>: cerrar sesión en
/// una pantalla dejaba la otra con la cuenta puesta y el listado cargado.
/// </summary>
public sealed class SesionCompartidaTests
{
    private static readonly Guid SerieUno = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static List<SerieDto> Coleccion() =>
    [
        new(SerieUno, "Bleach", "Glénat", [1, 2], [new TomoDto(Guid.NewGuid(), 1, "Normal")]),
    ];

    private static ServidorFalso Api()
    {
        var series = Coleccion();
        var pagina = new PaginaDeSeriesDto(
            [.. series],
            1,
            Listado.TamanoPagina,
            series.Count,
            series.Count,
            series.Sum(serie => serie.Total),
            Listado.Editoriales(series.Select(serie => serie.Editorial)).ToArray());

        return new((_, _) => Task.FromResult(
            ServidorFalso.Respuesta(
                HttpStatusCode.OK,
                JsonSerializer.Serialize(pagina, ContextoJson.Default.PaginaDeSeriesDto))));
    }

    private static (InicioViewModel Inicio, SerieViewModel Serie, ServicioSesion Servicio,
        SesionPagina Pagina, AlmacenFalso Almacen, InteraccionFalsa Interaccion, ServidorFalso Api) Crear()
    {
        var reloj = new RelojFalso(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
        var almacen = new AlmacenFalso();
        var autenticacion = new AutenticacionFalsa();
        var servicio = new ServicioSesion(autenticacion, almacen, reloj);
        var pagina = new SesionPagina(servicio);
        var api = Api();

        var cliente = new ClienteApi(new HttpClient(api)
        {
            BaseAddress = new Uri("https://api.example.test/"),
        });

        var salud = new ComprobadorDeSalud(
            new HttpClient(ServidorFalso.ConRespuesta(HttpStatusCode.OK, "Healthy"))
            {
                BaseAddress = new Uri("https://api.example.test/"),
            },
            reloj);

        var interaccion = new InteraccionFalsa();

        var inicio = new InicioViewModel(cliente, pagina, salud, NullLogger<InicioViewModel>.Instance)
        {
            Interaccion = interaccion,
        };

        var serie = new SerieViewModel(cliente, pagina, NullLogger<SerieViewModel>.Instance)
        {
            Interaccion = interaccion,
        };

        return (inicio, serie, servicio, pagina, almacen, interaccion, api);
    }

    [Fact]
    public async Task Cerrar_en_una_pantalla_limpia_la_otra_y_vuelve_una_sola_vez()
    {
        var contexto = Crear();
        var inicio = contexto.Inicio;
        var serie = contexto.Serie;

        Assert.Same(contexto.Pagina, inicio.Sesion);
        Assert.Same(contexto.Pagina, serie.Sesion);

        inicio.Activar();
        serie.Activar();

        await contexto.Pagina.IniciarSesionAsync();
        await inicio.IniciarAsync();

        Assert.True(inicio.HaySesion);
        Assert.True(serie.Sesion.HaySesion);
        Assert.Single(inicio.SeriesVisibles);

        // Se cierra desde el listado: el detalle oculto no navega dos veces.
        await inicio.CerrarSesionAsync();

        Assert.False(inicio.HaySesion);
        Assert.False(serie.Sesion.HaySesion);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Empty(inicio.SeriesVisibles);
        Assert.Equal(1, contexto.Interaccion.VecesVolver);
    }

    [Fact]
    public async Task Una_pantalla_oculta_deja_de_escuchar_la_sesion()
    {
        var contexto = Crear();
        var inicio = contexto.Inicio;
        var serie = contexto.Serie;

        inicio.Activar();
        serie.Activar();
        serie.Desactivar();

        await contexto.Pagina.IniciarSesionAsync();
        await inicio.IniciarAsync();
        await inicio.CerrarSesionAsync();

        Assert.False(serie.Sesion.HaySesion);
        Assert.Equal(0, contexto.Interaccion.VecesVolver);
        Assert.Empty(inicio.SeriesVisibles);
    }

    [Fact]
    public async Task Al_volver_con_la_sesion_cerrada_avisa_a_la_interfaz()
    {
        var contexto = Crear();
        var inicio = contexto.Inicio;

        inicio.Activar();
        await contexto.Pagina.IniciarSesionAsync();
        await inicio.IniciarAsync();
        Assert.True(inicio.MostrarLista);

        // El listado se oculta al abrir el diagnóstico y allí se cierra sesión.
        inicio.Desactivar();
        var propiedades = new List<string?>();
        inicio.PropertyChanged += (_, evento) => propiedades.Add(evento.PropertyName);
        await contexto.Pagina.CerrarSesionAsync();

        Assert.DoesNotContain(nameof(InicioViewModel.SinSesion), propiedades);

        inicio.Activar();
        await inicio.IniciarAsync();

        Assert.Contains(nameof(InicioViewModel.SinSesion), propiedades);
        Assert.True(inicio.SinSesion);
        Assert.False(inicio.MostrarLista);
        Assert.Empty(inicio.SeriesVisibles);
    }
}
