using System.Text.Json;
using Aplicacion = Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

public sealed class ContratoDelListadoTests
{
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void La_pagina_de_mi_coleccion_del_servidor_se_lee_con_el_contrato_del_cliente()
    {
        var obra = Guid.NewGuid();
        var servidor = new Aplicacion.PaginaDeMiColeccionDto(
            [new Aplicacion.GrupoMiColeccionDto(obra, "Óxido", "Cómic Nova", 2, 1, 3)],
            1,
            24,
            1,
            2,
            1,
            ["Cómic Nova"]);

        var json = JsonSerializer.Serialize(servidor, OpcionesWeb);
        var cliente = JsonSerializer.Deserialize(json, Cliente.ContextoJson.Default.PaginaDeMiColeccionDto);

        Assert.NotNull(cliente);
        Assert.Equal(1, cliente.Pagina);
        Assert.Equal(24, cliente.PorPagina);
        Assert.Equal(1, cliente.Total);
        Assert.Equal(2, cliente.TotalTengo);
        Assert.Equal(1, cliente.TotalLeido);
        Assert.Equal(["Cómic Nova"], cliente.Editoriales);
        var grupo = Assert.Single(cliente.Grupos);
        Assert.Equal(obra, grupo.ObraId);
        Assert.Equal("Óxido", grupo.Titulo);
        Assert.Equal("Cómic Nova", grupo.Editorial);
        Assert.Equal(2, grupo.Tengo);
        Assert.Equal(1, grupo.Leido);
        Assert.Equal(3, grupo.Total);
    }

    [Fact]
    public void El_detalle_de_obra_del_servidor_se_lee_con_el_contrato_del_cliente()
    {
        var obra = Guid.NewGuid();
        var coleccion = Guid.NewGuid();
        var ficha = Guid.NewGuid();
        var servidor = new Aplicacion.ObraMiColeccionDto(
            obra,
            "Óxido",
            coleccion,
            "Colección de prueba",
            "Cómic Nova",
            [
                new Aplicacion.FichaConEstadoDto(
                    ficha,
                    obra,
                    "Óxido",
                    coleccion,
                    "Colección de prueba",
                    "Cómic Nova",
                    2,
                    "Rústica",
                    "9780306406157",
                    true,
                    false),
            ]);

        var json = JsonSerializer.Serialize(servidor, OpcionesWeb);
        var cliente = JsonSerializer.Deserialize(json, Cliente.ContextoJson.Default.ObraMiColeccionDto);

        Assert.NotNull(cliente);
        Assert.Equal(obra, cliente.ObraId);
        Assert.Equal("Óxido", cliente.Titulo);
        Assert.Equal(coleccion, cliente.ColeccionId);
        Assert.Equal("Colección de prueba", cliente.Coleccion);
        Assert.Equal("Cómic Nova", cliente.Editorial);
        var leida = Assert.Single(cliente.Fichas);
        Assert.Equal(ficha, leida.Id);
        Assert.Equal(2, leida.Numero);
        Assert.Equal("Rústica", leida.Edicion);
        Assert.Equal("9780306406157", leida.CodigoEan);
        Assert.True(leida.Tengo);
        Assert.False(leida.Leido);
    }
}
