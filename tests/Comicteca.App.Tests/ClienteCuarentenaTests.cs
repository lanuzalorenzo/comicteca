using System.Net;
using Comicteca.App.Core;

namespace Comicteca.App.Tests;

public sealed class ClienteCuarentenaTests
{
    private static ClienteApi Api(ServidorFalso servidor) =>
        new(new HttpClient(servidor) { BaseAddress = new Uri("https://api.example.test/") });

    [Fact]
    public async Task Lista_la_cuarentena_del_contrato()
    {
        var id = Guid.NewGuid();
        var servidor = ServidorFalso.ConRespuesta(
            HttpStatusCode.OK,
            $$"""
            [
              {
                "id": "{{id}}",
                "serie": "Serie",
                "editorial": "Editorial",
                "numero": 3,
                "edicion": "Deluxe",
                "codigo": "9780306406157",
                "marca": "sin conciliar"
              }
            ]
            """);

        var filas = await Api(servidor).ListarCuarentenaAsync();

        var fila = Assert.Single(filas);
        Assert.Equal(id, fila.Id);
        Assert.Equal("Serie", fila.Serie);
        Assert.Equal("Editorial", fila.Editorial);
        Assert.Equal(3, fila.Numero);
        Assert.Equal("Deluxe", fila.Edicion);
        Assert.Equal("9780306406157", fila.Codigo);
        Assert.Equal("sin conciliar", fila.Marca);
        var peticion = Assert.Single(servidor.Peticiones);
        Assert.Equal("GET", peticion.Metodo);
        Assert.Equal("/api/cuarentena", peticion.Ruta);
        Assert.Equal(string.Empty, peticion.Consulta);
    }

    [Fact]
    public async Task Una_cuarentena_vacia_devuelve_lista_vacia()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.OK, "[]");

        var filas = await Api(servidor).ListarCuarentenaAsync();

        Assert.Empty(filas);
    }

    [Fact]
    public async Task Un_401_se_convierte_en_sesion_caducada()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.Unauthorized);

        await Assert.ThrowsAsync<SesionCaducadaException>(
            () => Api(servidor).ListarCuarentenaAsync());
    }

    [Fact]
    public async Task Un_500_se_convierte_en_error_de_api()
    {
        var servidor = ServidorFalso.ConRespuesta(HttpStatusCode.InternalServerError);

        var excepcion = await Assert.ThrowsAsync<ErrorApiException>(
            () => Api(servidor).ListarCuarentenaAsync());

        Assert.Equal(500, excepcion.Estado);
    }
}
