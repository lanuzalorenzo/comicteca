using System.Net;
using System.Text.Json;
using Comicteca.App.Core;
using Comicteca.Client;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

/// <summary>
/// El estado de sesión es uno solo para el listado y el detalle. Antes cada
/// ViewModel construía su propio <see cref="SesionPagina"/>: cerrar sesión en
/// una pantalla dejaba la otra con la cuenta puesta y el listado cargado.
/// </summary>
public sealed class SesionCompartidaTests
{
    private static readonly Guid ObraUno = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid FichaUno = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ColeccionId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static List<GrupoMiColeccionDto> Coleccion() =>
    [
        new(ObraUno, "Bleach", "Glénat", 1, 0, 2),
    ];

    private static ObraMiColeccionDto Obra() =>
        new(
            ObraUno,
            "Bleach",
            ColeccionId,
            "Bleach",
            "Glénat",
            [
                new FichaConEstadoDto(
                    FichaUno,
                    ObraUno,
                    "Bleach",
                    ColeccionId,
                    "Bleach",
                    "Glénat",
                    1,
                    "Normal",
                    "9780306406157",
                    true,
                    false),
            ]);

    private static ServidorFalso Api()
    {
        var grupos = Coleccion();
        var pagina = new PaginaDeMiColeccionDto(
            [.. grupos],
            1,
            Listado.PorPagina,
            grupos.Count,
            grupos.Sum(grupo => grupo.Tengo),
            grupos.Sum(grupo => grupo.Leido),
            Listado.Editoriales(grupos.Select(grupo => grupo.Editorial)).ToArray());

        return new((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (ruta == "/api/mi-coleccion")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    JsonSerializer.Serialize(pagina, ContextoJson.Default.PaginaDeMiColeccionDto)));
            }

            if (ruta == $"/api/mi-coleccion/{ObraUno}")
            {
                return Task.FromResult(ServidorFalso.Respuesta(
                    HttpStatusCode.OK,
                    JsonSerializer.Serialize(Obra(), ContextoJson.Default.ObraMiColeccionDto)));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
        });
    }

    private static (InicioViewModel Inicio, ObraViewModel Obra, ServicioSesion Servicio,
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

        var obra = new ObraViewModel(cliente, pagina, NullLogger<ObraViewModel>.Instance)
        {
            Interaccion = interaccion,
        };

        return (inicio, obra, servicio, pagina, almacen, interaccion, api);
    }

    [Fact]
    public async Task Cerrar_en_una_pantalla_limpia_la_otra_y_vuelve_una_sola_vez()
    {
        var contexto = Crear();
        var inicio = contexto.Inicio;
        var obra = contexto.Obra;

        Assert.Same(contexto.Pagina, inicio.Sesion);
        Assert.Same(contexto.Pagina, obra.Sesion);

        inicio.Activar();
        obra.Activar();

        await contexto.Pagina.IniciarSesionAsync();
        await inicio.IniciarAsync();
        await obra.IniciarAsync(ObraUno, "Glénat");

        Assert.True(inicio.HaySesion);
        Assert.True(obra.Sesion.HaySesion);
        Assert.Single(inicio.GruposVisibles);
        Assert.True(obra.HayObra);

        // Se cierra desde el listado: el detalle oculto no navega dos veces.
        await inicio.CerrarSesionAsync();

        Assert.False(inicio.HaySesion);
        Assert.False(obra.Sesion.HaySesion);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Empty(inicio.GruposVisibles);
        Assert.Equal(1, contexto.Interaccion.VecesVolver);
    }

    [Fact]
    public async Task Una_pantalla_oculta_deja_de_escuchar_la_sesion()
    {
        var contexto = Crear();
        var inicio = contexto.Inicio;
        var obra = contexto.Obra;

        inicio.Activar();
        obra.Activar();
        obra.Desactivar();

        await contexto.Pagina.IniciarSesionAsync();
        await inicio.IniciarAsync();
        await inicio.CerrarSesionAsync();

        Assert.False(obra.Sesion.HaySesion);
        Assert.Equal(0, contexto.Interaccion.VecesVolver);
        Assert.Empty(inicio.GruposVisibles);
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
        Assert.Empty(inicio.GruposVisibles);
    }
}
