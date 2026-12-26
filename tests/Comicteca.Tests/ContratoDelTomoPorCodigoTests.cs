using System.Text.Json;
using Aplicacion = Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

public sealed class ContratoDelTomoPorCodigoTests
{
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void La_ficha_con_estado_del_servidor_se_lee_con_el_contrato_del_cliente()
    {
        var idObra = Guid.NewGuid();
        var idFicha = Guid.NewGuid();
        var idColeccion = Guid.NewGuid();
        var servidor = new Aplicacion.FichaConEstadoDto(
            idFicha,
            idObra,
            "Óxido",
            idColeccion,
            "Colección de prueba",
            "Cómic Nova",
            2,
            "Rústica",
            "9780306406157",
            true,
            false);

        var json = JsonSerializer.Serialize(servidor, OpcionesWeb);
        var cliente = JsonSerializer.Deserialize(json, Cliente.ContextoJson.Default.FichaConEstadoDto);

        Assert.NotNull(cliente);
        Assert.Equal(idFicha, cliente.Id);
        Assert.Equal(idObra, cliente.ObraId);
        Assert.Equal("Óxido", cliente.Titulo);
        Assert.Equal(idColeccion, cliente.ColeccionId);
        Assert.Equal("Colección de prueba", cliente.Coleccion);
        Assert.Equal("Cómic Nova", cliente.Editorial);
        Assert.Equal(2, cliente.Numero);
        Assert.Equal("Rústica", cliente.Edicion);
        Assert.Equal("9780306406157", cliente.CodigoEan);
        Assert.True(cliente.Tengo);
        Assert.False(cliente.Leido);
    }

    [Fact]
    public void El_estado_de_cuenta_usa_camel_case_y_acepta_leido_sin_tengo()
    {
        var servidor = new Cliente.EstadoCuentaDto(false, true);
        var json = JsonSerializer.Serialize(servidor, Cliente.ContextoJson.Default.EstadoCuentaDto);

        Assert.Equal("{\"tengo\":false,\"leido\":true}", json);
        var leido = JsonSerializer.Deserialize(json, Cliente.ContextoJson.Default.EstadoCuentaDto);
        Assert.Equal(servidor, leido);
    }
}
