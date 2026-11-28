using System.Net;
using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ComprobadorSaludTests
{
    private static ComprobadorDeSalud Comprobador(
        ServidorFalso servidor,
        TimeSpan? timeout = null,
        RelojFalso? reloj = null)
    {
        var http = new HttpClient(servidor)
        {
            BaseAddress = new Uri("https://api.example.test/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(5),
        };

        return new ComprobadorDeSalud(http, reloj ?? new RelojFalso(DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task Una_respuesta_200_es_sana()
    {
        var estado = await Comprobador(ServidorFalso.ConRespuesta(HttpStatusCode.OK)).ComprobarAsync();

        Assert.True(estado.Sana);
        Assert.Equal("La API responde.", estado.Detalle);
    }

    [Fact]
    public async Task Un_503_no_es_sano_y_nombra_el_estado()
    {
        var estado = await Comprobador(ServidorFalso.ConRespuesta(HttpStatusCode.ServiceUnavailable)).ComprobarAsync();

        Assert.False(estado.Sana);
        Assert.Contains("503", estado.Detalle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Un_timeout_no_es_sano()
    {
        var servidor = new ServidorFalso(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return ServidorFalso.Respuesta(HttpStatusCode.OK);
        });

        var estado = await Comprobador(servidor, TimeSpan.FromMilliseconds(50)).ComprobarAsync();

        Assert.False(estado.Sana);
        Assert.Contains("no respondió", estado.Detalle, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Un_fallo_de_red_no_es_sano()
    {
        var servidor = new ServidorFalso((_, _) => throw new HttpRequestException("sin red"));

        var estado = await Comprobador(servidor).ComprobarAsync();

        Assert.False(estado.Sana);
        Assert.Contains("Sin conexión", estado.Detalle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task La_cancelacion_del_llamante_se_propaga()
    {
        var servidor = new ServidorFalso(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return ServidorFalso.Respuesta(HttpStatusCode.OK);
        });
        using var cancelacion = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Comprobador(servidor).ComprobarAsync(cancelacion.Token));
    }
}
