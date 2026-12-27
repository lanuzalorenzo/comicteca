using Comicteca.Api;

namespace Comicteca.Tests;

public sealed class ProveedorTests
{
    [Fact]
    public void Sqlite_sin_cadena_usa_el_archivo_local() =>
        Assert.Equal(ConfiguracionDatos.CadenaPorDefecto, ConfiguracionDatos.Cadena(cadena: null));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sqlite_sin_cadena_o_en_blanco_usa_el_archivo_local(string? cadena) =>
        Assert.Equal(ConfiguracionDatos.CadenaPorDefecto, ConfiguracionDatos.Cadena(cadena));

    [Fact]
    public void Sqlite_usa_la_cadena_recortada_tal_cual() =>
        Assert.Equal(
            "Data Source=/data/comicteca.db",
            ConfiguracionDatos.Cadena("  Data Source=/data/comicteca.db  "));
}
