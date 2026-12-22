using System.Text.Json;
using Aplicacion = Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

public sealed class ContratoDelTomoPorCodigoTests
{
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void El_tomo_por_codigo_del_servidor_se_lee_con_el_contrato_del_cliente()
    {
        var idSerie = Guid.NewGuid();
        var idTomo = Guid.NewGuid();
        var servidor = new Aplicacion.TomoPorCodigoDto(
            new Aplicacion.TomoEncontradoDto(idTomo, "9780306406157", 2, "Rústica"),
            new Aplicacion.SerieResumenDto(idSerie, "Óxido", "Cómic Nova"));

        var json = JsonSerializer.Serialize(servidor, OpcionesWeb);
        var cliente = JsonSerializer.Deserialize(json, Cliente.ContextoJson.Default.TomoPorCodigoDto);

        Assert.NotNull(cliente);
        Assert.Equal(idTomo, cliente.Tomo.Id);
        Assert.Equal("9780306406157", cliente.Tomo.Codigo);
        Assert.Equal(2, cliente.Tomo.Numero);
        Assert.Equal("Rústica", cliente.Tomo.Edicion);
        Assert.Equal(idSerie, cliente.Serie.Id);
        Assert.Equal("Óxido", cliente.Serie.Titulo);
        Assert.Equal("Cómic Nova", cliente.Serie.Editorial);
    }
}
