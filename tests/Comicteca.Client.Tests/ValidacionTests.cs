namespace Comicteca.Client.Tests;

public sealed class ValidacionTests
{
    [Theory]
    [InlineData(null, "Editorial", "El título es obligatorio.")]
    [InlineData("  ", "Editorial", "El título es obligatorio.")]
    [InlineData("Título", null, "La editorial es obligatoria.")]
    public void Serie_exige_titulo_y_editorial(string? titulo, string? editorial, string esperado)
    {
        Assert.Equal(esperado, Validacion.ValidarSerie(titulo, editorial));
    }

    [Fact]
    public void Serie_limita_longitudes()
    {
        Assert.Equal(
            $"El título no puede superar los {Validacion.TituloMaximo} caracteres.",
            Validacion.ValidarSerie(new string('a', Validacion.TituloMaximo + 1), "Editorial"));

        Assert.Equal(
            $"La editorial no puede superar los {Validacion.EditorialMaxima} caracteres.",
            Validacion.ValidarSerie("Título", new string('a', Validacion.EditorialMaxima + 1)));
    }

    [Fact]
    public void Serie_correcta_no_devuelve_error()
    {
        Assert.Null(Validacion.ValidarSerie("Título", "Editorial"));
    }

    [Theory]
    [InlineData("9780306406157", "9780306406157")]
    [InlineData(" 978-0-306-40615-7 ", "9780306406157")]
    [InlineData("978 0306 406157", "9780306406157")]
    [InlineData("0306406152", "9780306406157")]
    [InlineData("0-306-40615-2", "9780306406157")]
    [InlineData("080442957x", "9780804429573")]
    [InlineData("036000291452", "0036000291452")]
    public void Normaliza_a_ean13_los_codigos_validos(string entrada, string esperado)
    {
        var resultado = Validacion.NormalizarCodigo(entrada);

        Assert.True(resultado.EsValido);
        Assert.Null(resultado.Error);
        Assert.Equal(esperado, resultado.Codigo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("---")]
    public void Codigo_vacio_se_rechaza(string? entrada)
    {
        var resultado = Validacion.NormalizarCodigo(entrada);

        Assert.False(resultado.EsValido);
        Assert.Null(resultado.Codigo);
        Assert.Equal("El código EAN es obligatorio.", resultado.Error);
    }

    [Theory]
    [InlineData("978030640")]
    [InlineData("97803064061570")]
    [InlineData("978030640615X")]
    [InlineData("97803O64O6157")]
    [InlineData("12345678901")]
    [InlineData("03064061A2")]
    [InlineData("03064061521")]
    public void Codigo_con_formato_invalido_se_rechaza(string entrada)
    {
        var resultado = Validacion.NormalizarCodigo(entrada);

        Assert.False(resultado.EsValido);
        Assert.Null(resultado.Codigo);
        Assert.Equal(
            "El código EAN debe tener exactamente 13 dígitos.",
            resultado.Error);
    }

    [Theory]
    [InlineData("9780306406158")]
    [InlineData("0036000291453")]
    [InlineData("036000291453")]
    public void Codigo_con_digito_de_control_ean_incorrecto_se_rechaza(string entrada)
    {
        var resultado = Validacion.NormalizarCodigo(entrada);

        Assert.False(resultado.EsValido);
        Assert.Null(resultado.Codigo);
        Assert.Equal("El código EAN tiene un dígito de control inválido.", resultado.Error);
    }

    [Theory]
    [InlineData("0306406153")]
    [InlineData("030640615X")]
    public void Isbn10_con_digito_de_control_incorrecto_se_rechaza(string entrada)
    {
        var resultado = Validacion.NormalizarCodigo(entrada);

        Assert.False(resultado.EsValido);
        Assert.Null(resultado.Codigo);
        Assert.Equal("El código ISBN tiene un dígito de control inválido.", resultado.Error);
    }

    [Fact]
    public void Ruta_de_busqueda_por_codigo_codifica_la_entrada()
    {
        Assert.Equal(
            "api/catalogo/por-codigo/978-0-306-40615-7",
            ApiRutas.CatalogoPorCodigo("978-0-306-40615-7"));
        Assert.Equal(
            "api/catalogo/por-codigo/978%200306406157",
            ApiRutas.CatalogoPorCodigo("978 0306406157"));
    }
}
