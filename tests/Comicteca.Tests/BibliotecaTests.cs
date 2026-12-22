using System.Reflection;
using Comicteca.Domain;

namespace Comicteca.Tests;

public sealed class BibliotecaTests
{
    private const string EanUno = "9780306406157";
    private const string EanDos = "4006381333931";

    [Fact]
    public void Ficha_valida_conserva_coleccion_obra_y_edicion()
    {
        var biblioteca = new Biblioteca();
        var coleccion = biblioteca.AgregarColeccion(Guid.NewGuid(), "  Colección de prueba  ");
        var obra = biblioteca.AgregarObra(Guid.NewGuid(), coleccion.Id, "  Obra de prueba  ");
        var codigo = new CodigoEan(EanUno);
        var ficha = biblioteca.AgregarFicha(
            Guid.NewGuid(),
            obra.Id,
            "  Editorial de prueba  ",
            1,
            "  Rústica  ",
            codigo);

        Assert.Equal("Colección de prueba", coleccion.Nombre);
        Assert.Equal("Obra de prueba", obra.Titulo);
        Assert.Equal("Editorial de prueba", ficha.Editorial);
        Assert.Equal(1, ficha.Numero);
        Assert.Equal("Rústica", ficha.Edicion);
        Assert.Equal(codigo, ficha.CodigoEan);
        Assert.Same(coleccion, Assert.Single(biblioteca.Colecciones));
        Assert.Same(obra, Assert.Single(biblioteca.Obras));
        Assert.Same(ficha, Assert.Single(biblioteca.Fichas));
    }

    [Fact]
    public void Ficha_sin_codigo_ean_es_valida()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);
        var ficha = biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 1, "Rústica");

        Assert.Null(ficha.CodigoEan);
    }

    [Fact]
    public void Ficha_sin_numero_ni_edicion_es_valida_como_tomo_unico()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);
        var ficha = biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba");

        Assert.Null(ficha.Numero);
        Assert.Null(ficha.Edicion);
        Assert.Null(ficha.CodigoEan);
    }

    [Fact]
    public void Coleccion_sin_nombre_lanza()
    {
        Assert.Throws<ArgumentException>(() => new ColeccionBiblioteca(Guid.NewGuid(), " "));
    }

    [Fact]
    public void Obra_sin_titulo_lanza()
    {
        Assert.Throws<ArgumentException>(() => new ObraBiblioteca(Guid.NewGuid(), Guid.NewGuid(), " "));
    }

    [Fact]
    public void Obra_sin_coleccion_lanza()
    {
        Assert.Throws<ArgumentException>(() => new ObraBiblioteca(Guid.NewGuid(), Guid.Empty, "Obra de prueba"));
    }

    [Fact]
    public void Ficha_sin_editorial_lanza()
    {
        Assert.Throws<ArgumentException>(() => new FichaBiblioteca(Guid.NewGuid(), Guid.NewGuid(), " "));
    }

    [Fact]
    public void Ficha_sin_obra_lanza()
    {
        Assert.Throws<ArgumentException>(() => new FichaBiblioteca(Guid.NewGuid(), Guid.Empty, "Editorial de prueba"));
    }

    [Fact]
    public void Ficha_con_numero_cero_lanza()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FichaBiblioteca(Guid.NewGuid(), Guid.NewGuid(), "Editorial de prueba", 0));
    }

    [Fact]
    public void Coleccion_con_identificador_vacio_lanza()
    {
        Assert.Throws<ArgumentException>(() => new ColeccionBiblioteca(Guid.Empty, "Colección de prueba"));
    }

    [Fact]
    public void Obra_con_identificador_vacio_lanza()
    {
        Assert.Throws<ArgumentException>(() => new ObraBiblioteca(Guid.Empty, Guid.NewGuid(), "Obra de prueba"));
    }

    [Fact]
    public void Ficha_con_identificador_vacio_lanza()
    {
        Assert.Throws<ArgumentException>(() => new FichaBiblioteca(Guid.Empty, Guid.NewGuid(), "Editorial de prueba"));
    }

    [Fact]
    public void Longitudes_maximas_se_respetan()
    {
        var nombre = new string('a', ColeccionBiblioteca.NombreMaximo + 1);
        var titulo = new string('a', ObraBiblioteca.TituloMaximo + 1);
        var editorial = new string('a', FichaBiblioteca.EditorialMaxima + 1);
        var edicion = new string('a', FichaBiblioteca.EdicionMaxima + 1);

        Assert.Throws<ArgumentException>(() => new ColeccionBiblioteca(Guid.NewGuid(), nombre));
        Assert.Throws<ArgumentException>(() => new ObraBiblioteca(Guid.NewGuid(), Guid.NewGuid(), titulo));
        Assert.Throws<ArgumentException>(() => new FichaBiblioteca(Guid.NewGuid(), Guid.NewGuid(), editorial));
        Assert.Throws<ArgumentException>(() => new FichaBiblioteca(Guid.NewGuid(), Guid.NewGuid(), "Editorial", 1, edicion));
    }

    [Fact]
    public void Ficha_con_obra_inexistente_lanza()
    {
        var biblioteca = new Biblioteca();

        Assert.Throws<InvalidOperationException>(() =>
            biblioteca.AgregarFicha(Guid.NewGuid(), Guid.NewGuid(), "Editorial de prueba"));
    }

    [Fact]
    public void Obra_con_coleccion_inexistente_lanza()
    {
        var biblioteca = new Biblioteca();

        Assert.Throws<InvalidOperationException>(() =>
            biblioteca.AgregarObra(Guid.NewGuid(), Guid.NewGuid(), "Obra de prueba"));
    }

    [Fact]
    public void Dos_colecciones_con_el_mismo_identificador_lanzan()
    {
        var biblioteca = new Biblioteca();
        var id = Guid.NewGuid();
        biblioteca.AgregarColeccion(id, "Colección de prueba");

        Assert.Throws<InvalidOperationException>(() => biblioteca.AgregarColeccion(id, "Otra colección"));
    }

    [Fact]
    public void Dos_obras_con_el_mismo_identificador_lanzan()
    {
        var biblioteca = CrearBibliotecaConObra(out _);
        var id = Guid.NewGuid();
        var coleccionId = biblioteca.Colecciones.Single().Id;
        biblioteca.AgregarObra(id, coleccionId, "Obra de prueba");

        Assert.Throws<InvalidOperationException>(() => biblioteca.AgregarObra(id, coleccionId, "Otra obra"));
    }

    [Fact]
    public void Dos_fichas_con_el_mismo_identificador_lanzan()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);
        var id = Guid.NewGuid();
        biblioteca.AgregarFicha(id, obra.Id, "Editorial de prueba", 1, "Rústica");

        Assert.Throws<InvalidOperationException>(() =>
            biblioteca.AgregarFicha(id, obra.Id, "Editorial de prueba", 2, "Rústica"));
    }

    [Fact]
    public void Dos_fichas_sin_codigo_ean_no_son_duplicadas_por_codigo()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);

        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 1, "Rústica");
        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 2, "Rústica");

        Assert.Equal(2, biblioteca.Fichas.Count);
    }

    [Fact]
    public void Dos_fichas_con_el_mismo_ean_lanzan()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);
        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 1, "Rústica", new CodigoEan(EanUno));

        var excepcion = Assert.Throws<InvalidOperationException>(() =>
            biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 2, "Rústica", new CodigoEan(EanUno)));

        Assert.Contains("EAN", excepcion.Message);
    }

    [Fact]
    public void Dos_fichas_con_la_misma_edicion_lanzan()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);
        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 1, "Rústica");

        var excepcion = Assert.Throws<InvalidOperationException>(() =>
            biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 1, "Rústica"));

        Assert.Contains("misma obra", excepcion.Message);
    }

    [Fact]
    public void La_edicion_duplicada_ignora_mayusculas_y_minusculas()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);
        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 1, "Rústica");

        Assert.Throws<InvalidOperationException>(() =>
            biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "EDITORIAL DE PRUEBA", 1, "RÚSTICA"));
    }

    [Fact]
    public void Una_edicion_especial_comparte_obra_y_numero_sin_partir_la_obra()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);
        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 5, "Rústica", new CodigoEan(EanUno));
        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 5, "Edición Especial", new CodigoEan(EanDos));

        Assert.Single(biblioteca.Obras);
        Assert.Equal(2, biblioteca.Fichas.Count);
    }

    [Fact]
    public void Un_cambio_de_editorial_comparte_obra_y_coleccion()
    {
        var biblioteca = CrearBibliotecaConObra(out var obra);
        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Editorial de prueba", 1, "Rústica");
        biblioteca.AgregarFicha(Guid.NewGuid(), obra.Id, "Otra editorial", 2, "Rústica");

        Assert.Single(biblioteca.Colecciones);
        Assert.Single(biblioteca.Obras);
        Assert.Equal(2, biblioteca.Fichas.Count);
    }

    [Fact]
    public void El_modelo_de_Biblioteca_no_referencia_la_posesion()
    {
        var tipos = new[]
        {
            typeof(Biblioteca),
            typeof(ColeccionBiblioteca),
            typeof(ObraBiblioteca),
            typeof(FichaBiblioteca),
            typeof(CodigoEan)
        };

        foreach (var tipo in tipos)
        {
            var miembros = tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(propiedad => (propiedad.Name, Tipo: propiedad.PropertyType))
                .Concat(tipo.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .Select(campo => (campo.Name, Tipo: campo.FieldType)));

            foreach (var (nombre, tipoMiembro) in miembros)
            {
                Assert.False(
                    ReferenciaPosesion(tipoMiembro),
                    $"{tipo.Name}.{nombre} referencia la colección personal.");
            }
        }
    }

    private static Biblioteca CrearBibliotecaConObra(out ObraBiblioteca obra)
    {
        var biblioteca = new Biblioteca();
        var coleccion = biblioteca.AgregarColeccion(Guid.NewGuid(), "Colección de prueba");
        obra = biblioteca.AgregarObra(Guid.NewGuid(), coleccion.Id, "Obra de prueba");
        return biblioteca;
    }

    private static bool ReferenciaPosesion(Type tipo)
    {
        if (tipo == typeof(Serie) || tipo == typeof(Tomo))
        {
            return true;
        }

        if (tipo.IsArray)
        {
            return ReferenciaPosesion(tipo.GetElementType()!);
        }

        return tipo.IsGenericType && tipo.GetGenericArguments().Any(ReferenciaPosesion);
    }
}
