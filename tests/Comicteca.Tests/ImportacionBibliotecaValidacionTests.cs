using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;

namespace Comicteca.Tests;

/// <summary>
/// Pruebas unitarias de la validación de importación de la Biblioteca: formato,
/// obligatorios, duplicados en lote y contra la base, coherencia del número y
/// separación respecto del alta de la colección.
/// </summary>
public sealed class ImportacionBibliotecaValidacionTests
{
    private const string EanUno = "9780306406157";
    private const string EanDos = "4006381333931";

    [Fact]
    public void Importacion_valida_planifica_crear_coleccion_obra_y_ficha()
    {
        var fila = Fila(2, codigoEan: EanUno);

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [fila],
            EstadoBibliotecaImportacion.Vacio);

        Assert.True(resultado.EsValida);
        var plan = Assert.IsType<PlanImportacionBiblioteca>(resultado.Plan);
        var coleccion = Assert.Single(plan.ColeccionesNuevas);
        Assert.Equal("Colección A", coleccion.Nombre);
        var obra = Assert.Single(plan.ObrasNuevas);
        Assert.Equal("Obra A", obra.Titulo);
        Assert.Equal(coleccion.Id, obra.ColeccionId);
        var ficha = Assert.Single(plan.FichasNuevas);
        Assert.Equal(obra.Id, ficha.ObraId);
        Assert.Equal("Editorial X", ficha.Editorial);
        Assert.Equal(1, ficha.Numero);
        Assert.Equal("Rústica", ficha.Edicion);
        Assert.Equal(EanUno, ficha.CodigoEan);
        Assert.Empty(plan.FichasCorregidas);
    }

    [Fact]
    public void Importacion_valida_reutiliza_coleccion_y_obra_existentes()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: EanUno);

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, numero: "2", edicion: "Cartoné", codigoEan: EanDos)],
            estado);

        Assert.True(resultado.EsValida);
        var plan = Assert.IsType<PlanImportacionBiblioteca>(resultado.Plan);
        Assert.Empty(plan.ColeccionesNuevas);
        Assert.Empty(plan.ObrasNuevas);
        Assert.Single(plan.FichasNuevas);
        Assert.Equal(estado.Obras.Single().Id, plan.FichasNuevas.Single().ObraId);
        Assert.Empty(plan.FichasCorregidas);
    }

    [Fact]
    public void Importacion_valida_corrige_numero_y_edicion_identificando_por_ean()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: EanUno);

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, editorial: "Editorial X", numero: "2", edicion: "Cartoné", codigoEan: EanUno)],
            estado);

        Assert.True(resultado.EsValida);
        var plan = Assert.IsType<PlanImportacionBiblioteca>(resultado.Plan);
        Assert.Empty(plan.FichasNuevas);
        var correccion = Assert.Single(plan.FichasCorregidas);
        Assert.Equal(estado.Fichas.Single().Id, correccion.Id);
        Assert.Equal(estado.Obras.Single().Id, correccion.ObraId);
        Assert.Equal(2, correccion.Numero);
        Assert.Equal("Cartoné", correccion.Edicion);
        Assert.Equal(EanUno, correccion.CodigoEan);
    }

    [Fact]
    public void Importacion_valida_corrige_por_clave_natural_y_anade_ean()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: null);

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, editorial: " editorial x ", numero: "1", edicion: "rústica", codigoEan: EanUno)],
            estado);

        Assert.True(resultado.EsValida);
        var plan = Assert.IsType<PlanImportacionBiblioteca>(resultado.Plan);
        Assert.Empty(plan.FichasNuevas);
        var correccion = Assert.Single(plan.FichasCorregidas);
        Assert.Equal(estado.Fichas.Single().Id, correccion.Id);
        Assert.Equal(EanUno, correccion.CodigoEan);
        Assert.Equal("Editorial X".ToUpperInvariant(), correccion.Editorial.ToUpperInvariant());
    }

    [Fact]
    public void Importacion_al_corregir_titulo_y_coleccion_planifica_podar_obra_y_coleccion_antiguas()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: EanUno);
        var obraAnterior = estado.Obras.Single().Id;
        var coleccionAnterior = estado.Colecciones.Single().Id;

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, coleccion: "Colección B", titulo: "Obra B", codigoEan: EanUno)],
            estado);

        Assert.True(resultado.EsValida);
        var plan = Assert.IsType<PlanImportacionBiblioteca>(resultado.Plan);
        Assert.Equal(obraAnterior, Assert.Single(plan.ObrasEliminadas));
        Assert.Equal(coleccionAnterior, Assert.Single(plan.ColeccionesEliminadas));
        var coleccionNueva = Assert.Single(plan.ColeccionesNuevas);
        var obraNueva = Assert.Single(plan.ObrasNuevas);
        Assert.NotEqual(coleccionAnterior, coleccionNueva.Id);
        Assert.NotEqual(obraAnterior, obraNueva.Id);
        var correccion = Assert.Single(plan.FichasCorregidas);
        Assert.Equal(obraNueva.Id, correccion.ObraId);
    }

    [Fact]
    public void Importacion_al_corregir_solo_titulo_conserva_la_coleccion()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: EanUno);
        var obraAnterior = estado.Obras.Single().Id;

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, titulo: "Obra B", codigoEan: EanUno)],
            estado);

        Assert.True(resultado.EsValida);
        var plan = Assert.IsType<PlanImportacionBiblioteca>(resultado.Plan);
        Assert.Equal(obraAnterior, Assert.Single(plan.ObrasEliminadas));
        Assert.Empty(plan.ColeccionesEliminadas);
        Assert.Empty(plan.ColeccionesNuevas);
        var obraNueva = Assert.Single(plan.ObrasNuevas);
        Assert.Equal(estado.Colecciones.Single().Id, obraNueva.ColeccionId);
    }

    [Fact]
    public void Importacion_con_duplicado_en_lote_por_ean_se_rechaza_con_fila_campo_y_motivo()
    {
        var filas = new[]
        {
            Fila(2, titulo: "Obra A", numero: "1", codigoEan: EanUno),
            Fila(3, titulo: "Obra B", numero: "1", codigoEan: EanUno),
        };

        var resultado = ValidadorImportacionBiblioteca.Validar(filas, EstadoBibliotecaImportacion.Vacio);

        Assert.False(resultado.EsValida);
        Assert.Null(resultado.Plan);
        var error = Assert.Single(resultado.Errores, error => error.Fila == 3);
        Assert.Equal("CodigoEan", error.Campo);
        Assert.Contains("lote", error.Motivo, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("fila 2", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Importacion_con_duplicado_en_lote_por_clave_natural_se_rechaza()
    {
        var filas = new[]
        {
            Fila(2, titulo: "Misma Obra", editorial: "Editorial X", numero: "1", edicion: "Rústica"),
            Fila(3, titulo: "MISMA OBRA", editorial: "editorial x", numero: "1", edicion: "rústica"),
        };

        var resultado = ValidadorImportacionBiblioteca.Validar(filas, EstadoBibliotecaImportacion.Vacio);

        Assert.False(resultado.EsValida);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(3, error.Fila);
        Assert.Contains("lote", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Importacion_con_duplicado_contra_la_biblioteca_se_rechaza()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: EanUno);
        var obraId = estado.Obras.Single().Id;
        var segundaFicha = new FichaEnBiblioteca(
            Guid.NewGuid(),
            obraId,
            "Editorial X",
            2,
            "Rústica",
            EanDos);
        estado = estado with { Fichas = [.. estado.Fichas, segundaFicha] };

        // El EAN es de la ficha 1 y la clave natural (número 2) es de la ficha 2.
        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, editorial: "Editorial X", numero: "2", edicion: "Rústica", codigoEan: EanUno)],
            estado);

        Assert.False(resultado.EsValida);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(2, error.Fila);
        Assert.Equal("CodigoEan", error.Campo);
        Assert.Contains("Duplicado contra la biblioteca", error.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Importacion_que_corrige_una_ficha_a_la_clave_de_otra_se_rechaza()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: EanUno);
        var obraId = estado.Obras.Single().Id;
        var segundaFicha = new FichaEnBiblioteca(
            Guid.NewGuid(),
            obraId,
            "Editorial X",
            2,
            "Cartoné",
            EanDos);
        estado = estado with { Fichas = [.. estado.Fichas, segundaFicha] };

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, editorial: "Editorial X", numero: "2", edicion: "Cartoné", codigoEan: EanUno)],
            estado);

        Assert.False(resultado.EsValida);
        Assert.Contains(
            resultado.Errores,
            error => error.Fila == 2
                && error.Campo == "CodigoEan"
                && error.Motivo.Contains("Duplicado contra la biblioteca", StringComparison.Ordinal));
    }

    [Fact]
    public void Importacion_rechaza_dos_filas_que_tocan_la_misma_ficha()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: EanUno);
        var filas = new[]
        {
            Fila(2, editorial: "Editorial X", numero: "1", edicion: "Rústica", codigoEan: EanUno),
            Fila(3, editorial: "Editorial X", numero: "1", edicion: "Rústica"),
        };

        var resultado = ValidadorImportacionBiblioteca.Validar(filas, estado);

        Assert.False(resultado.EsValida);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(3, error.Fila);
        Assert.Contains("lote", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null, "Coleccion")]
    [InlineData("   ", "Coleccion")]
    [InlineData("", "Titulo")]
    [InlineData(" ", "Editorial")]
    public void Importacion_con_campo_obligatorio_ausente_se_rechaza_con_fila_campo_y_motivo(
        string? valor,
        string campo)
    {
        var fila = campo switch
        {
            "Coleccion" => Fila(2, coleccion: valor),
            "Titulo" => Fila(2, titulo: valor),
            _ => Fila(2, editorial: valor),
        };

        var resultado = ValidadorImportacionBiblioteca.Validar([fila], EstadoBibliotecaImportacion.Vacio);

        Assert.False(resultado.EsValida);
        Assert.Null(resultado.Plan);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(2, error.Fila);
        Assert.Equal(campo, error.Campo);
        Assert.Contains("obligatori", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("dos")]
    [InlineData("99999999999999999999")]
    public void Importacion_con_numero_incoherente_se_rechaza(string numero)
    {
        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, numero: numero)],
            EstadoBibliotecaImportacion.Vacio);

        Assert.False(resultado.EsValida);
        Assert.Null(resultado.Plan);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(2, error.Fila);
        Assert.Equal("Numero", error.Campo);
        Assert.Contains("entero positivo", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("978030640615")]
    [InlineData("9780306406158")]
    [InlineData("978-0306406157")]
    [InlineData("978 0306406157")]
    public void Importacion_con_ean_invalido_se_rechaza(string ean)
    {
        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, codigoEan: ean)],
            EstadoBibliotecaImportacion.Vacio);

        Assert.False(resultado.EsValida);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(2, error.Fila);
        Assert.Equal("CodigoEan", error.Campo);
        Assert.Contains("EAN", error.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Importacion_rechaza_longitudes_por_encima_del_maximo()
    {
        var fila = Fila(
            2,
            coleccion: new string('c', ColeccionBiblioteca.NombreMaximo + 1),
            titulo: new string('t', ObraBiblioteca.TituloMaximo + 1),
            editorial: new string('e', FichaBiblioteca.EditorialMaxima + 1),
            edicion: new string('d', FichaBiblioteca.EdicionMaxima + 1));

        var resultado = ValidadorImportacionBiblioteca.Validar([fila], EstadoBibliotecaImportacion.Vacio);

        Assert.False(resultado.EsValida);
        Assert.Equal(4, resultado.Errores.Count);
        Assert.Contains(resultado.Errores, error => error.Campo == "Coleccion");
        Assert.Contains(resultado.Errores, error => error.Campo == "Titulo");
        Assert.Contains(resultado.Errores, error => error.Campo == "Editorial");
        Assert.Contains(resultado.Errores, error => error.Campo == "Edicion");
    }

    [Fact]
    public void Importacion_rechaza_actualizar_a_un_ean_que_ya_usa_otro_tomo()
    {
        var estado = EstadoConFicha(editorial: "Editorial X", numero: 1, edicion: "Rústica", ean: EanUno);
        var otroTomo = new TomoEnBiblioteca(Guid.NewGuid(), Guid.NewGuid(), EanDos);
        estado = estado with { Tomos = [otroTomo] };

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, editorial: "Editorial X", numero: "1", edicion: "Rústica", codigoEan: EanDos)],
            estado);

        Assert.False(resultado.EsValida);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(2, error.Fila);
        Assert.Equal("CodigoEan", error.Campo);
        Assert.Contains("tomo", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Importacion_rechaza_alta_con_un_ean_que_ya_usa_otro_tomo()
    {
        var otroTomo = new TomoEnBiblioteca(Guid.NewGuid(), Guid.NewGuid(), EanDos);
        var estado = EstadoBibliotecaImportacion.Vacio with { Tomos = [otroTomo] };

        var resultado = ValidadorImportacionBiblioteca.Validar(
            [Fila(2, codigoEan: EanDos)],
            estado);

        Assert.False(resultado.EsValida);
        Assert.Null(resultado.Plan);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal(2, error.Fila);
        Assert.Equal("CodigoEan", error.Campo);
        Assert.Contains("tomo", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Importacion_vacia_se_rechaza()
    {
        var resultado = ValidadorImportacionBiblioteca.Validar([], EstadoBibliotecaImportacion.Vacio);

        Assert.False(resultado.EsValida);
        var error = Assert.Single(resultado.Errores);
        Assert.Equal("Importación", error.Campo);
        Assert.Contains("filas", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void El_mantenimiento_no_forma_parte_del_alta_de_la_coleccion()
    {
        Assert.NotEqual(typeof(ISerieWriter), typeof(IMantenimientoBiblioteca));
        Assert.False(typeof(ISerieWriter).IsAssignableFrom(typeof(IMantenimientoBiblioteca)));
        Assert.DoesNotContain(
            typeof(ISerieWriter).GetMethods(),
            metodo => metodo.ReturnType == typeof(ResultadoImportacionBiblioteca)
                || metodo.GetParameters().Any(parametro =>
                    parametro.ParameterType == typeof(FilaImportacionBiblioteca)));
        Assert.DoesNotContain(typeof(EfSerieWriter).GetInterfaces(), interfaz => interfaz == typeof(IMantenimientoBiblioteca));
        Assert.DoesNotContain(
            typeof(IMantenimientoBiblioteca).GetMethods(),
            metodo => metodo.GetParameters().Any(parametro =>
                parametro.ParameterType == typeof(ISerieWriter)));
    }

    private static FilaImportacionBiblioteca Fila(
        int fila,
        string? coleccion = "Colección A",
        string? titulo = "Obra A",
        string? editorial = "Editorial X",
        string? numero = "1",
        string? edicion = "Rústica",
        string? codigoEan = null) =>
        new(fila, coleccion, titulo, editorial, numero, edicion, codigoEan);

    private static EstadoBibliotecaImportacion EstadoConFicha(
        string editorial,
        int? numero,
        string? edicion,
        string? ean)
    {
        var coleccionId = Guid.NewGuid();
        var obraId = Guid.NewGuid();
        var fichaId = Guid.NewGuid();
        return new EstadoBibliotecaImportacion(
            [new ColeccionEnBiblioteca(coleccionId, "Colección A")],
            [new ObraEnBiblioteca(obraId, coleccionId, "Obra A")],
            [new FichaEnBiblioteca(fichaId, obraId, editorial, numero, edicion, ean)],
            []);
    }
}
