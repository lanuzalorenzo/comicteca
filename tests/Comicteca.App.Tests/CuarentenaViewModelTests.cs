using System.Net;
using System.Text.Json;
using System.Windows.Input;
using Comicteca.App.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Comicteca.App.Tests;

public sealed class CuarentenaViewModelTests
{
    private sealed record Contexto(
        CuarentenaViewModel Vm,
        ServidorFalso Api,
        SesionPagina Pagina,
        AlmacenFalso Almacen,
        AutenticacionFalsa Autenticacion);

    private static readonly Guid FilaUno = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid FilaDos = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static FilaCuarentenaDto[] Filas() =>
    [
        new(FilaUno, "Óxido", "Cómic Nova", 2, "Integral", "9780306406157", "sin conciliar"),
        new(FilaDos, "Sin código", "Otra editorial", null, null, null, "sin conciliar"),
    ];

    private static string JsonFilas() =>
        JsonSerializer.Serialize(Filas(), ContextoJson.Default.FilaCuarentenaDtoArray);

    private static ServidorFalso ApiDeCuarentena(string? json = null, int? totalLlamadas = null)
    {
        var llamadas = 0;
        return new((peticion, _) =>
        {
            var ruta = peticion.RequestUri?.AbsolutePath ?? "/";
            if (peticion.Method.Method != "GET" || ruta != "/api/cuarentena")
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.NotFound));
            }

            llamadas++;
            if (totalLlamadas is { } total && llamadas < total)
            {
                return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.InternalServerError));
            }

            return Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.OK, json ?? JsonFilas()));
        });
    }

    private static Contexto Crear(ServidorFalso? api = null, bool conSesion = true)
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
        var servidor = api ?? ApiDeCuarentena();
        var cliente = new ClienteApi(new HttpClient(servidor)
        {
            BaseAddress = new Uri("https://api.example.test/"),
        });

        var vm = new CuarentenaViewModel(cliente, pagina, NullLogger<CuarentenaViewModel>.Instance);
        vm.Activar();
        return new Contexto(vm, servidor, pagina, almacen, autenticacion);
    }

    [Fact]
    public async Task Sin_sesion_no_llama_a_la_api_y_pide_entrar()
    {
        var contexto = Crear(conSesion: false);

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.SinSesion);
        Assert.False(contexto.Vm.HaySesion);
        Assert.False(contexto.Vm.MostrarLista);
        Assert.False(contexto.Vm.MostrarVacio);
        Assert.DoesNotContain(contexto.Api.Peticiones, peticion => peticion.Ruta == "/api/cuarentena");
    }

    [Fact]
    public async Task Con_sesion_carga_las_filas_sin_conciliar_en_solo_lectura()
    {
        var contexto = Crear();

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.HaySesion);
        Assert.False(contexto.Vm.Cargando);
        Assert.False(contexto.Vm.HayError);
        Assert.True(contexto.Vm.MostrarLista);
        Assert.False(contexto.Vm.MostrarVacio);
        Assert.True(contexto.Vm.HayFilas);
        Assert.Equal("2 filas sin conciliar", contexto.Vm.Resumen);
        Assert.Equal(2, contexto.Vm.Filas.Count);

        var primera = contexto.Vm.Filas[0];
        Assert.Equal("sin conciliar", primera.Marca);
        Assert.Equal("Óxido", primera.Titulo);
        Assert.Equal("Cómic Nova · N.º 2 · Integral", primera.Detalle);
        Assert.Equal("Código: 9780306406157", primera.Codigo);
        Assert.True(primera.HayCodigo);

        var segunda = contexto.Vm.Filas[1];
        Assert.Equal("sin conciliar", segunda.Marca);
        Assert.Equal("Sin código", segunda.Titulo);
        Assert.Equal("Otra editorial · Sin número", segunda.Detalle);
        Assert.Equal(string.Empty, segunda.Codigo);
        Assert.False(segunda.HayCodigo);

        Assert.All(
            typeof(FilaCuarentenaVista).GetProperties(),
            propiedad => Assert.False(typeof(ICommand).IsAssignableFrom(propiedad.PropertyType)));
        var peticion = Assert.Single(contexto.Api.Peticiones);
        Assert.Equal("GET", peticion.Metodo);
        Assert.Equal("/api/cuarentena", peticion.Ruta);
    }

    [Fact]
    public async Task La_cuarentena_vacia_se_muestra_sin_filas()
    {
        var contexto = Crear(ApiDeCuarentena(json: "[]"));

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.MostrarLista);
        Assert.True(contexto.Vm.MostrarVacio);
        Assert.False(contexto.Vm.HayFilas);
        Assert.Equal("0 filas sin conciliar", contexto.Vm.Resumen);
        Assert.Empty(contexto.Vm.Filas);
    }

    [Fact]
    public async Task Un_error_de_carga_se_puede_reintentar()
    {
        var contexto = Crear(ApiDeCuarentena(totalLlamadas: 2));

        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.HayError);
        Assert.Equal(Cuarentena.Error, contexto.Vm.Error);
        Assert.False(contexto.Vm.MostrarLista);
        Assert.Empty(contexto.Vm.Filas);

        await contexto.Vm.CargarAsync();

        Assert.False(contexto.Vm.HayError);
        Assert.Null(contexto.Vm.Error);
        Assert.True(contexto.Vm.MostrarLista);
        Assert.Equal(2, contexto.Vm.Filas.Count);
        Assert.Equal(2, contexto.Api.Peticiones.Count);
    }

    [Fact]
    public async Task Un_401_limpia_la_sesion_y_avisa_en_la_cabecera()
    {
        var contexto = Crear(new ServidorFalso((_, _) =>
            Task.FromResult(ServidorFalso.Respuesta(HttpStatusCode.Unauthorized))));

        await contexto.Vm.IniciarAsync();

        Assert.False(contexto.Vm.HaySesion);
        Assert.True(contexto.Vm.SinSesion);
        Assert.False(contexto.Vm.MostrarLista);
        Assert.Empty(contexto.Vm.Filas);
        Assert.Empty(contexto.Almacen.Valores);
        Assert.Equal("La sesión ha caducado. Vuelve a iniciar sesión.", contexto.Pagina.ErrorSesion);
    }

    [Fact]
    public async Task Cerrar_sesion_limpia_las_filas_de_la_cuarentena()
    {
        var contexto = Crear();

        await contexto.Vm.IniciarAsync();
        Assert.Equal(2, contexto.Vm.Filas.Count);

        await contexto.Pagina.CerrarSesionAsync();

        Assert.False(contexto.Vm.HaySesion);
        Assert.True(contexto.Vm.SinSesion);
        Assert.Empty(contexto.Vm.Filas);
        Assert.False(contexto.Vm.HayFilas);
        Assert.False(contexto.Vm.MostrarLista);
    }

    [Fact]
    public async Task Al_volver_sin_sesion_no_reutiliza_las_filas_anteriores()
    {
        var contexto = Crear();
        await contexto.Vm.IniciarAsync();
        Assert.Equal(2, contexto.Vm.Filas.Count);

        contexto.Vm.Desactivar();
        await contexto.Pagina.CerrarSesionAsync();
        contexto.Vm.Activar();
        await contexto.Vm.IniciarAsync();

        Assert.True(contexto.Vm.SinSesion);
        Assert.Empty(contexto.Vm.Filas);
        Assert.Single(contexto.Api.Peticiones);
    }
}
