using System.Net;
using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ManejadoresTests
{
    private static ServicioSesion SesionCon(string? token)
    {
        var almacen = new AlmacenFalso();
        if (token is not null)
        {
            almacen.Valores[ServicioSesion.ClaveAcceso] = token;
        }

        var sesion = new ServicioSesion(almacen);
        sesion.RestaurarAsync().GetAwaiter().GetResult();
        return sesion;
    }

    [Fact]
    public async Task Autorizacion_pone_el_token()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, "{}");
        var manejador = new ManejadorDeAutorizacion(SesionCon("token-secreto")) { InnerHandler = servidor };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        await http.GetAsync("api/mi-coleccion");

        Assert.Equal("token-secreto", Assert.Single(servidor.Peticiones).Token);
    }

    [Fact]
    public async Task Autorizacion_sin_token_no_envia_la_peticion()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, "{}");
        var manejador = new ManejadorDeAutorizacion(SesionCon(null)) { InnerHandler = servidor };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        await Assert.ThrowsAsync<SesionCaducadaException>(() => http.GetAsync("api/mi-coleccion"));
        Assert.Empty(servidor.Peticiones);
    }

    [Fact]
    public async Task El_registro_no_escribe_el_token_ni_el_cuerpo()
    {
        var registro = new RegistroFalso<ManejadorDeRegistro>();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            """{ "mensaje": "cuerpo-de-respuesta-secreto" }""");
        var manejador = new ManejadorDeRegistro(registro) { InnerHandler = servidor };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "api/mi-coleccion")
        {
            Content = new StringContent("""{ "titulo": "cuerpo-de-peticion-secreto" }"""),
        };
        peticion.Headers.Authorization = new("Bearer", "token-super-secreto");

        await http.SendAsync(peticion);

        var mensaje = Assert.Single(registro.Mensajes);
        Assert.Contains("/api/mi-coleccion", mensaje, StringComparison.Ordinal);
        Assert.Contains("200", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("token-super-secreto", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("cuerpo-de-peticion-secreto", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("cuerpo-de-respuesta-secreto", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_registro_de_un_fallo_tampoco_lleva_el_cuerpo()
    {
        var registro = new RegistroFalso<ManejadorDeRegistro>();
        var servidor = new ServidorFalso((_, _) => throw new HttpRequestException("fallo sin datos"));
        var manejador = new ManejadorDeRegistro(registro) { InnerHandler = servidor };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync("api/mi-coleccion"));

        var mensaje = Assert.Single(registro.Mensajes);
        Assert.Contains("HttpRequestException", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain("token", mensaje, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Las_rutas_con_identificadores_se_enmascaran()
    {
        var identificador = Guid.NewGuid();
        var registro = new RegistroFalso<ManejadorDeRegistro>();
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, "{}");
        var manejador = new ManejadorDeRegistro(registro) { InnerHandler = servidor };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        await http.GetAsync($"api/cuenta/fichas/{identificador}/estado");

        var mensaje = Assert.Single(registro.Mensajes);
        Assert.Contains("/api/cuenta/fichas/{id}/estado", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain(identificador.ToString(), mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Los_codigos_buscados_se_enmascaran_en_el_registro()
    {
        const string codigo = "9780306406157";
        var registro = new RegistroFalso<ManejadorDeRegistro>();
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, "{}");
        var manejador = new ManejadorDeRegistro(registro) { InnerHandler = servidor };
        using var http = new HttpClient(manejador) { BaseAddress = new Uri("https://api.example.test/") };

        await http.GetAsync($"api/catalogo/por-codigo/{codigo}");

        var mensaje = Assert.Single(registro.Mensajes);
        Assert.Contains("/api/catalogo/por-codigo/{codigo}", mensaje, StringComparison.Ordinal);
        Assert.DoesNotContain(codigo, mensaje, StringComparison.Ordinal);
    }
}
