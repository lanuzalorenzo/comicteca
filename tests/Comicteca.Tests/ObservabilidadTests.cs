using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using LL.Observabilidad;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Comicteca.Tests;

/// <summary>
/// La API registra las escrituras por el paquete compartido: el identificador
/// va en la línea y en el alcance, la traza W3C entra en el alcance y la carga
/// —título, editorial y edición— no aparece nunca. La fuente y el medidor llevan
/// el nombre propio de la API, no el de la cola de eventos.
/// </summary>
public sealed class ObservabilidadTests
{
    private const string Traza = "0af7651916cd43dd8448eb211c80319c";
    private const string Titulo = "Serie confidencial 8f0c";
    private const string Editorial = "Editorial confidencial 31a2";
    private const string Edicion = "Edición confidencial 5e9b";

    [Fact]
    public async Task Las_cuatro_escrituras_registran_solo_el_id()
    {
        var capturador = new Capturador();
        using var factory = new ApiFactoryConRegistro(capturador);

        var respuesta = await factory.Cliente()
            .PostAsJsonAsync("/api/series", new { titulo = Titulo, editorial = Editorial });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var serie = await respuesta.Content.ReadFromJsonAsync<RespuestaDePrueba>();
        Assert.NotNull(serie);

        var fichaId = await factory.CrearFichaBibliotecaAsync(1, Edicion);
        var tomoRespuesta = await factory.Cliente()
            .PostAsJsonAsync(
                $"/api/series/{serie.Id}/tomos",
                new { fichaBibliotecaId = fichaId });
        Assert.Equal(HttpStatusCode.Created, tomoRespuesta.StatusCode);
        var tomo = await tomoRespuesta.Content.ReadFromJsonAsync<RespuestaDePrueba>();
        Assert.NotNull(tomo);

        var bajaTomo = await factory.Cliente()
            .DeleteAsync($"/api/series/{serie.Id}/tomos/{tomo.Id}");
        Assert.Equal(HttpStatusCode.NoContent, bajaTomo.StatusCode);

        var bajaSerie = await factory.Cliente().DeleteAsync($"/api/series/{serie.Id}");
        Assert.Equal(HttpStatusCode.NoContent, bajaSerie.StatusCode);

        var registros = capturador.Registros.ToArray();
        // Alta de serie, alta de tomo, baja de tomo y baja de serie.
        Assert.Equal(
            [120, 121, 122, 123],
            registros.Select(registro => registro.Evento)
                .Where(evento => evento is >= 120 and <= 123)
                .Order()
                .ToArray());

        var texto = string.Concat(registros.Select(registro => registro.Mensaje));
        var alcances = string.Concat(
            registros.SelectMany(registro => registro.Alcances).Select(Valor));
        foreach (var carga in new[] { Titulo, Editorial, Edicion })
        {
            Assert.DoesNotContain(carga, texto);
            Assert.DoesNotContain(carga, alcances);
        }

        var creada = Uno(registros, 120);
        Assert.Contains(serie.Id.ToString(), creada.Mensaje);
        Assert.Contains(ParesDe(creada), par => par.Key == "serie.id" && Equals(par.Value, serie.Id));

        var borrada = Uno(registros, 121);
        Assert.Contains(serie.Id.ToString(), borrada.Mensaje);
        Assert.Contains(ParesDe(borrada), par => par.Key == "serie.id" && Equals(par.Value, serie.Id));

        foreach (var evento in new[] { 122, 123 })
        {
            var registro = Uno(registros, evento);
            Assert.Contains(serie.Id.ToString(), registro.Mensaje);
            Assert.Contains(tomo.Id.ToString(), registro.Mensaje);
            Assert.Contains(ParesDe(registro), par => par.Key == "serie.id" && Equals(par.Value, serie.Id));
            Assert.Contains(ParesDe(registro), par => par.Key == "tomo.id" && Equals(par.Value, tomo.Id));
        }
    }

    [Fact]
    public async Task La_traza_de_la_peticion_entra_en_el_alcance_del_registro()
    {
        var capturador = new Capturador();
        using var factory = new ApiFactoryConRegistro(capturador);
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/series")
        {
            Content = JsonContent.Create(new
            {
                titulo = "Serie con traza 7d1e",
                editorial = "Editorial con traza 4c2a",
            }),
        };
        peticion.Headers.Add("traceparent", $"00-{Traza}-b7ad6b7169203331-01");

        var respuesta = await factory.Cliente().SendAsync(peticion);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var registros = capturador.Registros.ToArray();
        // La línea de la escritura, la del registro propio, no una de EF.
        var creada = Assert.Single(registros, registro => registro.Evento == 120);
        Assert.Contains("creada", creada.Mensaje);
        Assert.Contains(
            creada.Alcances.SelectMany(Pares),
            par => par.Key == "TraceId" && Equals(par.Value, Traza));
    }

    [Fact]
    public void La_fuente_y_el_medidor_son_los_de_la_api()
    {
        using var factory = new ApiFactory();

        var opciones = factory.Services.GetRequiredService<OpcionesDeObservabilidad>();
        var telemetria = factory.Services.GetRequiredService<Telemetria>();

        Assert.Equal("ComictecaApi", opciones.NombreDeLaFuente);
        Assert.Equal("ComictecaApi", telemetria.Nombre);
    }

    private static IEnumerable<KeyValuePair<string, object?>> Pares(object? alcance) =>
        alcance switch
        {
            IEnumerable<KeyValuePair<string, object?>> pares => pares,
            KeyValuePair<string, object?> par => [par],
            _ => [],
        };

    private static string Valor(object? alcance) =>
        string.Join(" ", Pares(alcance).Select(par => $"{par.Key}={par.Value}"));

    private static RegistroCapturado Uno(RegistroCapturado[] registros, int evento) =>
        Assert.Single(registros, registro => registro.Evento == evento);

    private static IEnumerable<KeyValuePair<string, object?>> ParesDe(RegistroCapturado registro) =>
        registro.Alcances.SelectMany(Pares);

    private sealed class RespuestaDePrueba
    {
        public Guid Id { get; set; }
    }

    private sealed class ApiFactoryConRegistro(Capturador capturador) : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureLogging(registro => registro.AddProvider(capturador));
        }
    }

    private sealed class Capturador : ILoggerProvider, ISupportExternalScope
    {
        private IExternalScopeProvider? _alcances;

        public ConcurrentQueue<RegistroCapturado> Registros { get; } = new();

        public ILogger CreateLogger(string categoria) => new RegistroDePrueba(this);

        public void SetScopeProvider(IExternalScopeProvider alcances) => _alcances = alcances;

        public void Dispose()
        {
        }

        private void Anotar(LogLevel nivel, int evento, string mensaje)
        {
            var alcances = new List<object?>();
            _alcances?.ForEachScope((alcance, lista) => ((List<object?>)lista!).Add(alcance), alcances);
            Registros.Enqueue(new RegistroCapturado(nivel, evento, mensaje, alcances));
        }

        private sealed class RegistroDePrueba(Capturador dueno) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel nivel) => true;

            public void Log<TState>(
                LogLevel nivel,
                EventId evento,
                TState estado,
                Exception? excepcion,
                Func<TState, Exception?, string> formatear) =>
                dueno.Anotar(nivel, evento.Id, formatear(estado, excepcion));
        }
    }

    private sealed record RegistroCapturado(LogLevel Nivel, int Evento, string Mensaje, List<object?> Alcances);
}
