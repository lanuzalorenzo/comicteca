using System.Text.Json;
using Aplicacion = Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

public sealed class ContratoDeLaCuarentenaTests
{
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void La_cuarentena_del_servidor_se_lee_con_el_contrato_del_cliente()
    {
        var conCodigo = Guid.NewGuid();
        var sinCodigo = Guid.NewGuid();
        Aplicacion.FilaCuarentenaDto[] servidor =
        [
            new(conCodigo, "Óxido", "Cómic Nova", 2, "Integral", "9780306406157", "sin conciliar"),
            new(sinCodigo, "Sin código", "Otra editorial", null, null, null, "sin conciliar"),
        ];

        var json = JsonSerializer.Serialize(servidor, OpcionesWeb);
        var cliente = JsonSerializer.Deserialize(json, Cliente.Formato.Cuarentena);

        Assert.NotNull(cliente);
        Assert.Equal(2, cliente.Length);
        Assert.Equal(conCodigo, cliente[0].Id);
        Assert.Equal("Óxido", cliente[0].Serie);
        Assert.Equal("Cómic Nova", cliente[0].Editorial);
        Assert.Equal(2, cliente[0].Numero);
        Assert.Equal("Integral", cliente[0].Edicion);
        Assert.Equal("9780306406157", cliente[0].Codigo);
        Assert.Equal("sin conciliar", cliente[0].Marca);
        Assert.Equal(sinCodigo, cliente[1].Id);
        Assert.Null(cliente[1].Numero);
        Assert.Null(cliente[1].Edicion);
        Assert.Null(cliente[1].Codigo);
        Assert.Equal("sin conciliar", cliente[1].Marca);
    }
}
