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
    public async Task Cae_al_detail_cuando_no_hay_errors()
    {
        using var respuesta = new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent("""{ "detail": "Ya existe." }"""),
        };

        Assert.Equal("Ya existe.", await Formato.LeerErrorAsync(respuesta));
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
}
