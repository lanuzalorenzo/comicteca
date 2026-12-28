using System.Diagnostics;
using System.Net;
using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class TelemetriaTests
{
    [Fact]
    public async Task Cada_peticion_deja_una_actividad_con_metodo_ruta_y_estado()
    {
        var actividades = new List<Activity>();

        using var escucha = new ActivityListener
        {
            ShouldListenTo = fuente => fuente.Name == TelemetriaApi.NombreFuente,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) =>
                ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = actividad => actividades.Add(actividad),
        };

        ActivitySource.AddActivityListener(escucha);

        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, "{}");
        var manejador = new ManejadorDeTelemetria { InnerHandler = servidor };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        await http.GetAsync("api/mi-coleccion");

        var actividad = Assert.Single(actividades);
        Assert.Contains("GET", actividad.DisplayName, StringComparison.Ordinal);
        Assert.Contains("/api/mi-coleccion", actividad.DisplayName, StringComparison.Ordinal);
        Assert.Equal("GET", actividad.GetTagItem("http.request.method"));
        Assert.Equal(200, actividad.GetTagItem("http.response.status_code"));
        Assert.Null(actividad.GetTagItem("authorization"));
    }

    [Fact]
    public async Task Un_fallo_tambien_registra_la_actividad()
    {
        var actividades = new List<Activity>();
        using var escucha = new ActivityListener
        {
            ShouldListenTo = fuente => fuente.Name == TelemetriaApi.NombreFuente,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = actividad => actividades.Add(actividad),
        };
        ActivitySource.AddActivityListener(escucha);

        var manejador = new ManejadorDeTelemetria
        {
            InnerHandler = new ServidorFalso((_, _) => throw new HttpRequestException("sin red")),
        };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync("api/mi-coleccion"));

        var actividad = Assert.Single(actividades);
        Assert.Equal("HttpRequestException", actividad.GetTagItem("error.type"));
        Assert.Equal(ActivityStatusCode.Error, actividad.Status);
    }

    [Fact]
    public async Task La_telemetria_no_expone_el_codigo_buscado()
    {
        const string codigo = "9780306406157";
        var actividades = new List<Activity>();
        using var escucha = new ActivityListener
        {
            ShouldListenTo = fuente => fuente.Name == TelemetriaApi.NombreFuente,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = actividad => actividades.Add(actividad),
        };
        ActivitySource.AddActivityListener(escucha);

        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, "{}");
        var manejador = new ManejadorDeTelemetria { InnerHandler = servidor };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        await http.GetAsync($"api/catalogo/por-codigo/{codigo}");

        var actividad = Assert.Single(actividades);
        Assert.Equal("/api/catalogo/por-codigo/{codigo}", actividad.GetTagItem("url.path"));
        Assert.DoesNotContain(codigo, actividad.DisplayName, StringComparison.Ordinal);
    }
}
