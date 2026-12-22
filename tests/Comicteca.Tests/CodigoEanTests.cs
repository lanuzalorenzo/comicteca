using Comicteca.Domain;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

public sealed class CodigoEanTests
{
    [Fact]
    public void Ean_valido_conserva_sus_trece_digitos()
    {
        var codigo = new CodigoEan("9780306406157");

        Assert.Equal("9780306406157", codigo.Valor);
        Assert.Equal("9780306406157", codigo.ToString());
    }

    [Theory]
    [InlineData("978030640615")]
    [InlineData("97803064061570")]
    [InlineData("978030640615X")]
    [InlineData("978-0306406157")]
    [InlineData("978 0306406157")]
    [InlineData(" 9780306406157")]
    public void Ean_con_formato_invalido_lanza(string valor)
    {
        Assert.Throws<ArgumentException>(() => new CodigoEan(valor));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Ean_vacio_lanza(string valor)
    {
        Assert.Throws<ArgumentException>(() => new CodigoEan(valor));
    }

    [Fact]
    public void Ean_con_digito_de_control_incorrecto_lanza()
    {
        var excepcion = Assert.Throws<ArgumentException>(() => new CodigoEan("9780306406158"));

        Assert.Contains("dígito de control", excepcion.Message);
    }

    [Theory]
    [InlineData("9780306406157")]
    [InlineData("978-0-306-40615-7")]
    [InlineData("0306406152")]
    [InlineData("080442957X")]
    [InlineData("036000291452")]
    public void Contrato_y_dominio_aceptan_el_mismo_codigo_normalizado(string entrada)
    {
        var normalizado = Cliente.Validacion.NormalizarCodigo(entrada);

        Assert.True(normalizado.EsValido);
        var dominio = new CodigoEan(normalizado.Codigo!);
        Assert.Equal(normalizado.Codigo, dominio.Valor);
    }

    [Theory]
    [InlineData("9780306406158")]
    [InlineData("978030640615X")]
    [InlineData("978-0306406158")]
    [InlineData("12345")]
    public void Contrato_y_dominio_rechazan_los_mismos_codigos_invalidos(string entrada)
    {
        var normalizado = Cliente.Validacion.NormalizarCodigo(entrada);

        Assert.False(normalizado.EsValido);
        Assert.Throws<ArgumentException>(() => new CodigoEan(entrada));
    }

    [Fact]
    public void Dominio_solo_admite_el_canonico_y_el_contrato_normaliza_la_entrada()
    {
        Assert.Throws<ArgumentException>(() => new CodigoEan("978-0-306-40615-7"));

        var normalizado = Cliente.Validacion.NormalizarCodigo("978-0-306-40615-7");

        Assert.Equal("9780306406157", new CodigoEan(normalizado.Codigo!).Valor);
    }
}
