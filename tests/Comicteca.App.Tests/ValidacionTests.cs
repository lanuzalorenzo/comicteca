using Comicteca.Client;

namespace Comicteca.App.Tests;

public sealed class ValidacionTests
{
    [Theory]
    [InlineData(null, "Editorial", "El título es obligatorio.")]
    [InlineData("  ", "Editorial", "El título es obligatorio.")]
    [InlineData("Título", null, "La editorial es obligatoria.")]
    [InlineData("Título", "  ", "La editorial es obligatoria.")]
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
}
