using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using LL.Observabilidad;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Comicteca.Tests;

/// <summary>
/// La API registra las escrituras de estado por el paquete compartido: el
/// identificador de la ficha va en la línea y en el alcance, la traza W3C entra
/// en el alcance y la carga —título, editorial y edición— no aparece nunca. La
/// fuente y el medidor llevan el nombre propio de la API, no el de la cola de eventos.
/// </summary>
public sealed class ObservabilidadTests
{
    private const string Traza = "0af7651916cd43dd8448eb211c80319c";
    private const string Titulo = "Obra confidencial 8f0c";
    private const string Editorial = "Editorial confidencial 31a2";
    private const string Edicion = "Edición confidencial 5e9b";

    [Fact]
    public async Task Las_escrituras_de_estado_registran_solo_el_id()
    {
        var capturador = new Capturador();
        using var factory = new ApiFactoryConRegistro(capturador);
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, Edicion, titulo: Titulo, editorial: Editorial);
        var cliente = factory.Cliente();

        var primera = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true, leido = false });
        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);

        var segunda = await cliente.PutAsJsonAsync(
            $"/api/cuenta/fichas/{fichaId}/estado",
            new { tengo = true, leido = true });
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);

        var registros = capturador.Registros.ToArray();
        var escrituras = registros.Where(registro => registro.Evento == 124).ToArray();
        Assert.Equal(2, escrituras.Length);

        var texto = string.Concat(registros.Select(registro => registro.Mensaje));
        var alcances = string.Concat(
            registros.SelectMany(registro => registro.Alcances).Select(Valor));
        foreach (var carga in new[] { Titulo, Editorial, Edicion })
        {
            Assert.DoesNotContain(carga, texto);
            Assert.DoesNotContain(carga, alcances);
        }

        Assert.All(escrituras, escritura =>
        {
            Assert.Contains(fichaId.ToString(), escritura.Mensaje);
            Assert.Contains(ParesDe(escritura), par => par.Key == "ficha.id" && Equals(par.Value, fichaId));
        });
    }

    [Fact]
    public async Task La_traza_de_la_peticion_entra_en_el_alcance_del_registro()
    {
        var capturador = new Capturador();
        using var factory = new ApiFactoryConRegistro(capturador);
        var fichaId = await factory.CrearFichaBibliotecaAsync(1, Edicion, titulo: Titulo, editorial: Editorial);
        using var peticion = new HttpRequestMessage(HttpMethod.Put, $"/api/cuenta/fichas/{fichaId}/estado")
        {
            Content = JsonContent.Create(new { tengo = false, leido = true }),
        };
        peticion.Headers.Add("traceparent", $"00-{Traza}-b7ad6b7169203331-01");

        var respuesta = await factory.Cliente().SendAsync(peticion);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var registros = capturador.Registros.ToArray();
        var creada = Assert.Single(registros, registro => registro.Evento == 124);
        Assert.Contains("guardados", creada.Mensaje);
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

    private static IEnumerable<KeyValuePair<string, object?>> ParesDe(RegistroCapturado registro) =>
        registro.Alcances.SelectMany(Pares);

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
