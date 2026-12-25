using System.Text.Json;
using Aplicacion = Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

public sealed class ContratoDeLaBibliotecaTests
{
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void La_pagina_de_fichas_del_servidor_se_lee_con_el_contrato_del_cliente()
    {
        var idFicha = Guid.NewGuid();
        var idObra = Guid.NewGuid();
        var idColeccion = Guid.NewGuid();
        var servidor = new Aplicacion.PaginaDeFichasBibliotecaDto(
            [
                new Aplicacion.FichaBibliotecaDto(
                    idFicha,
                    idObra,
                    "Óxido",
                    idColeccion,
                    "Colección de prueba",
                    "Cómic Nova",
                    2,
                    "Rústica",
                    "9780306406157"),
            ],
            1,
            24,
            1);

        var json = JsonSerializer.Serialize(servidor, OpcionesWeb);
        var cliente = JsonSerializer.Deserialize(json, Cliente.Formato.PaginaBiblioteca);

        Assert.NotNull(cliente);
        Assert.Equal(1, cliente.Pagina);
        Assert.Equal(24, cliente.PorPagina);
        Assert.Equal(1, cliente.Total);
        var ficha = Assert.Single(cliente.Fichas);
        Assert.Equal(idFicha, ficha.Id);
        Assert.Equal(idObra, ficha.ObraId);
        Assert.Equal("Óxido", ficha.Titulo);
        Assert.Equal(idColeccion, ficha.ColeccionId);
        Assert.Equal("Colección de prueba", ficha.Coleccion);
        Assert.Equal("Cómic Nova", ficha.Editorial);
        Assert.Equal(2, ficha.Numero);
        Assert.Equal("Rústica", ficha.Edicion);
        Assert.Equal("9780306406157", ficha.CodigoEan);
    }

    [Fact]
    public void Los_resultados_de_alta_e_importacion_usan_camel_case_en_el_contrato()
    {
        var servidor = new Cliente.ResultadoAltaBibliotecaDto(Guid.NewGuid(), Guid.NewGuid());
        var jsonAlta = JsonSerializer.Serialize(servidor, Cliente.ContextoJson.Default.ResultadoAltaBibliotecaDto);
        Assert.Contains("\"serieId\"", jsonAlta, StringComparison.Ordinal);
        Assert.Contains("\"tomoId\"", jsonAlta, StringComparison.Ordinal);

        var importacion = new Cliente.ResultadoImportacionBibliotecaDto(
            true,
            2,
            1,
            [new Cliente.ErrorImportacionBibliotecaDto(3, "CodigoEan", "Duplicado")]);
        var jsonImportacion = JsonSerializer.Serialize(importacion, Cliente.ContextoJson.Default.ResultadoImportacionBibliotecaDto);
        Assert.Contains("\"importada\"", jsonImportacion, StringComparison.Ordinal);
        Assert.Contains("\"corregidas\"", jsonImportacion, StringComparison.Ordinal);
        Assert.Contains("\"errores\"", jsonImportacion, StringComparison.Ordinal);
        Assert.Contains("\"codigoEan\"", JsonSerializer.Serialize(
            new Cliente.PeticionFichaBiblioteca("C", "T", "E", 1, null, "9780306406157"),
            Cliente.ContextoJson.Default.PeticionFichaBiblioteca), StringComparison.Ordinal);

        var leida = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(importacion, OpcionesWeb),
            Cliente.Formato.ImportacionBiblioteca);
        Assert.NotNull(leida);
        Assert.True(leida.Importada);
        Assert.Equal(2, leida.Creadas);
        Assert.Equal(1, leida.Corregidas);
        var error = Assert.Single(leida.Errores);
        Assert.Equal(3, error.Fila);
        Assert.Equal("CodigoEan", error.Campo);
        Assert.Equal("Duplicado", error.Motivo);
    }
}
