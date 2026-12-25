using System.Net;

namespace Comicteca.Client.Tests;

public sealed class ErroresTests
{
    [Fact]
    public async Task Lee_los_errores_de_validacion()
    {
        using var respuesta = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{ "errors": { "Titulo": ["El título es obligatorio."] } }"""),
        };

        Assert.Equal("El título es obligatorio.", await Formato.LeerErrorAsync(respuesta));
    }

    [Fact]
    public async Task Lee_los_errores_por_campo_fila_y_motivo()
    {
        using var respuesta = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(
                """
                {
                  "errors": {
                    "titulo": ["Fila 2: El título es obligatorio."],
                    "codigoEan": ["Fila 3: Dígito de control inválido.", "Motivo sin fila."]
                  }
                }
                """),
        };

        var problema = await Formato.LeerProblemaAsync(respuesta);

        Assert.Equal(
            "Fila 2: El título es obligatorio. Fila 3: Dígito de control inválido. Motivo sin fila.",
            problema.Mensaje);
        Assert.Collection(
            problema.Errores,
            error =>
            {
                Assert.Equal(2, error.Fila);
                Assert.Equal("Titulo", error.Campo);
                Assert.Equal("El título es obligatorio.", error.Motivo);
            },
            error =>
            {
                Assert.Equal(3, error.Fila);
                Assert.Equal("CodigoEan", error.Campo);
                Assert.Equal("Dígito de control inválido.", error.Motivo);
            },
            error =>
            {
                Assert.Equal(0, error.Fila);
                Assert.Equal("CodigoEan", error.Campo);
                Assert.Equal("Motivo sin fila.", error.Motivo);
            });
    }

    [Fact]
    public async Task Cae_al_detail_cuando_no_hay_errors()
    {
        using var respuesta = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent("""{ "detail": "Ya existe." }"""),
        };

        Assert.Equal("Ya existe.", await Formato.LeerErrorAsync(respuesta));
    }

    [Fact]
    public async Task El_parseo_de_errores_respeta_la_cancelacion()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var respuesta = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new ContenidoCancelable(),
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Formato.LeerProblemaAsync(respuesta, cts.Token));
    }

    [Fact]
    public async Task Un_cuerpo_que_no_es_json_usa_el_estado()
    {
        using var respuesta = new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("no es json"),
        };

        Assert.Equal("Error 400.", await Formato.LeerErrorAsync(respuesta));
    }

    private sealed class ContenidoCancelable : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            Task.FromException(new InvalidOperationException("No debe leerse sin cancelación."));

        protected override Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken) =>
            Task.Delay(Timeout.Infinite, cancellationToken);

        protected override bool TryComputeLength(out long length)
        {
            length = -1;
            return false;
        }
    }
}
