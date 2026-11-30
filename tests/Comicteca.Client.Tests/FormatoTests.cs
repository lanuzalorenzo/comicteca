namespace Comicteca.Client.Tests;

public sealed class FormatoTests
{
    private static SerieDto Serie(params int?[] numeros) =>
        new(Guid.NewGuid(), "Serie", "Editorial", numeros,
            numeros.Select((numero, indice) => new TomoDto(Guid.NewGuid(), numero, indice == 0 ? "Rústica" : null)).ToArray());

    [Fact]
    public void Sin_tomos_lo_dice()
    {
        Assert.Equal("Sin tomos", Formato.Texto(Serie()));
    }

    [Fact]
    public void Un_solo_tomo_no_lleva_rango()
    {
        Assert.Equal("1 tomo", Formato.Texto(Serie(1)));
    }

    [Fact]
    public void Numeros_contiguos_se_resumen_en_un_rango()
    {
        Assert.Equal("3 tomos · 1–3", Formato.Texto(Serie(1, 2, 3)));
    }

    [Fact]
    public void Numeros_con_huecos_se_enumeran()
    {
        Assert.Equal("3 tomos: 1, 2, 4", Formato.Texto(Serie(1, 2, 4)));
    }

    [Fact]
    public void Tomos_sin_numerar_se_cuentan()
    {
        Assert.Equal("2 tomos sin numerar", Formato.Texto(Serie(null, null)));
    }

    [Fact]
    public void Mezcla_de_numerados_y_sin_numerar_no_inventa_rango()
    {
        Assert.Equal("2 tomos", Formato.Texto(Serie(1, null)));
    }

    [Fact]
    public void Etiqueta_del_tomo_unico_y_de_la_edicion()
    {
        Assert.Equal("Tomo 3", Formato.EtiquetaTomo(new TomoDto(Guid.NewGuid(), 3, null)));
        Assert.Equal("Tomo único · Integral", Formato.EtiquetaTomo(new TomoDto(Guid.NewGuid(), null, "Integral")));
    }
}
