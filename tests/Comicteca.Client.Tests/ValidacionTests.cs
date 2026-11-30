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
    [InlineData("")]
    [InlineData(null)]
    public void Numero_vacio_es_un_tomo_unico(string? numero)
    {
        Assert.Null(Validacion.LeerNumero(numero, out var convertido));
        Assert.Null(convertido);
    }

    [Fact]
    public void Numero_se_convierte()
    {
        Assert.Null(Validacion.LeerNumero(" 12 ", out var convertido));
        Assert.Equal(12, convertido);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    public void Numero_rechaza_valores_invalidos(string numero)
    {
        Assert.NotNull(Validacion.LeerNumero(numero, out var convertido));
        Assert.Null(convertido);
    }

    [Fact]
    public void Tomo_limita_la_edicion_y_rechaza_cero()
    {
        Assert.Null(Validacion.ValidarTomo(1, "Rústica"));
        Assert.Equal(
            $"La edición no puede superar los {Validacion.EdicionMaxima} caracteres.",
            Validacion.ValidarTomo(1, new string('a', Validacion.EdicionMaxima + 1)));
        Assert.Equal("El número de tomo debe ser positivo.", Validacion.ValidarTomo(0, null));
    }
}
