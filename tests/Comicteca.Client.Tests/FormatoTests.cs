using System.Net;

namespace Comicteca.Client.Tests;

public sealed class FormatoTests
{
    private static FichaConEstadoDto Ficha(
        int? numero = 3,
        string? edicion = "Rústica",
        string? coleccion = "Colección",
        string? codigo = "9780306406157",
        bool tengo = false,
        bool leido = false) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Obra",
            Guid.NewGuid(),
            coleccion ?? string.Empty,
            "Editorial",
            numero,
            edicion,
            codigo,
            tengo,
            leido);

    [Fact]
    public void La_etiqueta_de_la_ficha_indica_tomo_unico_o_numero_y_edicion()
    {
        Assert.Equal("Tomo 3 · Rústica", MiColeccion.EtiquetaFicha(Ficha()));
        Assert.Equal("Tomo 3", MiColeccion.EtiquetaFicha(Ficha(edicion: null)));
        Assert.Equal("Tomo único · Integral", MiColeccion.EtiquetaFicha(Ficha(numero: null, edicion: "Integral")));
        Assert.Equal("Tomo único", MiColeccion.EtiquetaFicha(Ficha(numero: null, edicion: null)));
    }

    [Fact]
    public void El_detalle_y_el_codigo_no_inventan_datos_vacios()
    {
        Assert.Equal("Editorial · Tomo 3 · Rústica · Colección", MiColeccion.Detalle(Ficha()));
        Assert.Equal("Editorial · Tomo 3", MiColeccion.Detalle(Ficha(coleccion: null, edicion: null)));
        Assert.Equal("EAN/ISBN: 9780306406157", MiColeccion.Codigo(Ficha()));
        Assert.Equal("Sin código EAN/ISBN", MiColeccion.Codigo(Ficha(codigo: null)));
    }

    [Fact]
    public void El_resumen_de_estados_distingue_tengo_leido_y_sin_marcas()
    {
        Assert.Equal("Tengo", MiColeccion.ResumenEstados(Ficha(tengo: true)));
        Assert.Equal("Leído", MiColeccion.ResumenEstados(Ficha(leido: true)));
        Assert.Equal("Tengo · Leído", MiColeccion.ResumenEstados(Ficha(tengo: true, leido: true)));
        Assert.Equal("Sin marcas", MiColeccion.ResumenEstados(Ficha()));
    }

    [Fact]
    public void El_resumen_del_grupo_cuenta_tengo_leido_y_total_del_catalogo()
    {
        Assert.Equal(
            "Tengo 2 · 5 en catálogo",
            MiColeccion.ResumenGrupo(new GrupoMiColeccionDto(Guid.NewGuid(), "Obra", "Editorial", 2, 0, 5)));
        Assert.Equal(
            "Tengo 2 · Leído 1 · 5 en catálogo",
            MiColeccion.ResumenGrupo(new GrupoMiColeccionDto(Guid.NewGuid(), "Obra", "Editorial", 2, 1, 5)));
        Assert.Equal(
            "Leído 1 · 5 en catálogo",
            MiColeccion.ResumenGrupo(new GrupoMiColeccionDto(Guid.NewGuid(), "Obra", "Editorial", 0, 1, 5)));
        Assert.Equal(
            "Sin marcas · 5 en catálogo",
            MiColeccion.ResumenGrupo(new GrupoMiColeccionDto(Guid.NewGuid(), "Obra", "Editorial", 0, 0, 5)));
    }

    [Fact]
    public void Las_etiquetas_de_recuento_separan_tengo_leido_y_catalogo()
    {
        Assert.Equal("Tengo 2", MiColeccion.EtiquetaTengo(2));
        Assert.Equal("Leído 1", MiColeccion.EtiquetaLeido(1));
        Assert.Equal("5 en catálogo", MiColeccion.EtiquetaCatalogo(5));
        Assert.Equal("Sin marcas", MiColeccion.SinMarcas);
        Assert.True(MiColeccion.EstaSinMarcas(0, 0));
        Assert.False(MiColeccion.EstaSinMarcas(1, 0));
        Assert.False(MiColeccion.EstaSinMarcas(0, 1));
    }

    [Fact]
    public void Los_errores_de_codigo_y_estado_tienen_mensaje_estable()
    {
        Assert.Equal(MiColeccion.NoEncontrada, MiColeccion.MensajeErrorCodigo(HttpStatusCode.NotFound));
        Assert.Equal(MiColeccion.CodigoInvalido, MiColeccion.MensajeErrorCodigo(HttpStatusCode.BadRequest));
        Assert.Equal(MiColeccion.ErrorBusqueda, MiColeccion.MensajeErrorCodigo(HttpStatusCode.InternalServerError));
        Assert.Equal("La ficha ya no existe en el catálogo.", MiColeccion.MensajeErrorEstado(HttpStatusCode.NotFound));
        Assert.Equal("La petición de estado no es válida.", MiColeccion.MensajeErrorEstado(HttpStatusCode.BadRequest));
        Assert.Equal(MiColeccion.ErrorEstado, MiColeccion.MensajeErrorEstado(HttpStatusCode.InternalServerError));
        Assert.Equal("Tengo: sí", MiColeccion.DescripcionToggle(MiColeccion.Tengo, true));
        Assert.Equal("Leído: no", MiColeccion.DescripcionToggle(MiColeccion.Leido, false));
    }
}
