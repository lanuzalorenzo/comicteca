using System.Reflection;
using Comicteca.Domain;

namespace Comicteca.Tests;

public sealed class TomoTests
{
    [Fact]
    public void Sin_ficha_de_biblioteca_lanza()
    {
        Assert.Throws<ArgumentException>(() => new Tomo(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty));
    }

    [Fact]
    public void Tomo_nuevo_no_copia_numero_ni_edicion()
    {
        var fichaId = Guid.NewGuid();
        var tomo = new Tomo(Guid.NewGuid(), Guid.NewGuid(), fichaId);

        Assert.Equal(fichaId, tomo.FichaBibliotecaId);
        Assert.Null(tomo.NumeroHeredado);
        Assert.Null(tomo.EdicionHeredada);
        Assert.Null(tomo.Codigo);
    }

    [Fact]
    public void Tomo_no_expone_campos_de_catalogo_editables()
    {
        var propiedades = typeof(Tomo)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance);

        Assert.DoesNotContain(propiedades, propiedad => propiedad.Name is "Numero" or "Edicion" or "Titulo" or "Editorial");
        Assert.All(propiedades, propiedad =>
            Assert.Null(propiedad.GetSetMethod(nonPublic: false)));
    }

    [Fact]
    public void La_ficha_de_biblioteca_no_expone_campos_de_catalogo_editables()
    {
        var propiedades = typeof(FichaBiblioteca)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance);

        Assert.All(propiedades, propiedad =>
            Assert.Null(propiedad.GetSetMethod(nonPublic: false)));
    }

    [Fact]
    public void Codigo_ean_es_opcional_y_se_conserva_cuando_existe()
    {
        var codigo = new CodigoEan("9780306406157");
        var tomo = new Tomo(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), codigo);

        Assert.Same(codigo, tomo.Codigo);
    }

    [Fact]
    public void Ficha_con_numero_cero_lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new FichaBiblioteca(Guid.NewGuid(), Guid.NewGuid(), "Editorial", 0));
    }

    [Fact]
    public void Edicion_demasiado_larga_lanza()
    {
        var edicion = new string('a', FichaBiblioteca.EdicionMaxima + 1);

        Assert.Throws<ArgumentException>(() =>
            new FichaBiblioteca(Guid.NewGuid(), Guid.NewGuid(), "Editorial", 1, edicion));
    }

    [Fact]
    public void Serie_sin_titulo_lanza()
    {
        Assert.Throws<ArgumentException>(() => new Serie(Guid.NewGuid(), " ", "Norma"));
    }

    [Fact]
    public void Titulo_demasiado_largo_lanza()
    {
        var titulo = new string('a', Serie.TituloMaximo + 1);

        Assert.Throws<ArgumentException>(() => new Serie(Guid.NewGuid(), titulo, "Norma"));
    }

    [Fact]
    public void Editorial_demasiado_larga_lanza()
    {
        var editorial = new string('a', Serie.EditorialMaxima + 1);

        Assert.Throws<ArgumentException>(() => new Serie(Guid.NewGuid(), "Serie", editorial));
    }

    [Fact]
    public void Serie_agrega_tomo_con_ficha_de_biblioteca()
    {
        var serie = new Serie(Guid.NewGuid(), "Serie de prueba", "Editorial de prueba");
        var fichaId = Guid.NewGuid();
        var codigo = new CodigoEan("9780306406157");

        var tomo = serie.AgregarTomo(fichaId, codigo);

        Assert.Equal(fichaId, tomo.FichaBibliotecaId);
        Assert.Equal(codigo, tomo.Codigo);
        Assert.Same(tomo, Assert.Single(serie.Tomos));
    }
}
