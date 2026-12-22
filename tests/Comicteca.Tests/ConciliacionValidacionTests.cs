using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;

namespace Comicteca.Tests;

/// <summary>
/// Pruebas puras de la validación de conciliación, del lector del CSV de la
/// colección y de los DTOs de solo lectura, sin base de datos.
/// </summary>
public sealed class ConciliacionValidacionTests
{
    private const string EanUno = "9780306406157";
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Validacion_acepta_campos_con_espacios_numero_opcional_y_codigo_canonico()
    {
        var resultado = ValidadorConciliacion.Validar(
        [
            new FilaConciliacion(2, "  Serie A  ", " Editorial X ", " 1 ", " Rústica ", EanUno),
            new FilaConciliacion(3, "Serie Única", "Editorial Y", null, null, null),
        ]);

        Assert.True(resultado.EsValida);
        Assert.Empty(resultado.Errores);
        Assert.Collection(
            resultado.Filas,
            fila =>
            {
                Assert.Equal(2, fila.Fila);
                Assert.Equal("Serie A", fila.Serie);
                Assert.Equal("Editorial X", fila.Editorial);
                Assert.Equal(1, fila.Numero);
                Assert.Equal("Rústica", fila.Edicion);
                Assert.Equal(EanUno, fila.Codigo);
            },
            fila =>
            {
                Assert.Equal(3, fila.Fila);
                Assert.Equal("Serie Única", fila.Serie);
                Assert.Null(fila.Numero);
                Assert.Null(fila.Edicion);
                Assert.Null(fila.Codigo);
            });
    }

    [Fact]
    public void Validacion_rechaza_obligatorios_numero_longitudes_y_codigo_con_fila_y_campo()
    {
        var resultado = ValidadorConciliacion.Validar(
        [
            new FilaConciliacion(2, " ", "Editorial X", "1", "Rústica", null),
            new FilaConciliacion(3, "Serie A", null, "1", "Rústica", null),
            new FilaConciliacion(4, "Serie A", "Editorial X", "0", "Rústica", null),
            new FilaConciliacion(5, "Serie A", "Editorial X", "-2", "Rústica", null),
            new FilaConciliacion(6, "Serie A", "Editorial X", "uno", "Rústica", null),
            new FilaConciliacion(7, "Serie A", "Editorial X", "1", new string('e', FilaEnCuarentena.EdicionMaxima + 1), null),
            new FilaConciliacion(8, new string('s', Serie.TituloMaximo + 1), "Editorial X", "1", null, null),
            new FilaConciliacion(9, "Serie A", new string('e', Serie.EditorialMaxima + 1), "1", null, null),
            new FilaConciliacion(10, "Serie A", "Editorial X", "1", null, "12345"),
        ]);

        Assert.False(resultado.EsValida);
        Assert.Empty(resultado.Filas);
        Assert.Collection(
            resultado.Errores,
            error => AssertError(error, 2, "Serie"),
            error => AssertError(error, 3, "Editorial"),
            error => AssertError(error, 4, "Numero"),
            error => AssertError(error, 5, "Numero"),
            error => AssertError(error, 6, "Numero"),
            error => AssertError(error, 7, "Edicion"),
            error => AssertError(error, 8, "Serie"),
            error => AssertError(error, 9, "Editorial"),
            error => AssertError(error, 10, "Codigo"));
    }

    [Fact]
    public void Lector_csv_lee_el_conjunto_de_demostracion_de_65_filas_con_coma_en_el_titulo()
    {
        var ruta = Path.Combine(RaizDelRepositorio(), "data", "coleccion.csv");
        var lectura = LectorCsvColeccion.Leer(File.ReadAllText(ruta));

        Assert.Empty(lectura.Errores);
        Assert.Equal(65, lectura.Filas.Count);
        Assert.Equal(20, lectura.Filas.Select(fila => (fila.Serie, fila.Editorial)).Distinct().Count());
        Assert.All(lectura.Filas, fila => Assert.Null(fila.Codigo));

        var especial = Assert.Single(lectura.Filas, fila => fila.Serie == "El mapa de los días rotos #5 Edición Especial");
        Assert.Null(especial.Numero);
        Assert.Equal("Cartoné con sobrecubierta", especial.Edicion);

        var conComa = lectura.Filas.Where(fila => fila.Serie == "Un invierno largo, muy largo").ToList();
        Assert.Equal(3, conComa.Count);
        Assert.Equal([1, 2, 3], conComa.Select(fila => int.Parse(fila.Numero!, CultureInfo.InvariantCulture)).ToArray());
    }

    [Fact]
    public void Lector_csv_admite_quinta_columna_de_codigo_y_respeta_comillas_y_crlf()
    {
        const string csv =
            "\uFEFFSerie,Editorial,Numero,Edicion,CodigoEan\r\n" +
            "\"Un invierno largo, muy largo\",Tusitala,1,\"Rústica \"\"especial\"\"\",978-0-306-40615-7\r\n" +
            "\r\n" +
            "Serie Única,Sello Anexo,,Rústica,\r\n";

        var lectura = LectorCsvColeccion.Leer(csv);

        Assert.Empty(lectura.Errores);
        Assert.Collection(
            lectura.Filas,
            fila =>
            {
                Assert.Equal(2, fila.Fila);
                Assert.Equal("Un invierno largo, muy largo", fila.Serie);
                Assert.Equal("Rústica \"especial\"", fila.Edicion);
                Assert.Equal("978-0-306-40615-7", fila.Codigo);
            },
            fila =>
            {
                Assert.Equal(4, fila.Fila);
                Assert.Equal("Serie Única", fila.Serie);
                Assert.Null(fila.Numero);
                Assert.Null(fila.Codigo);
            });
    }

    [Theory]
    [InlineData("Codigo")]
    [InlineData("CodigoEan")]
    [InlineData("Isbn")]
    public void Lector_csv_admite_los_alias_de_la_quinta_columna_de_codigo(string columna)
    {
        var csv =
            $"Serie,Editorial,Numero,Edicion,{columna}\n" +
            "Serie Única,Sello Anexo,1,Rústica,9780306406157\n";

        var lectura = LectorCsvColeccion.Leer(csv);

        Assert.Empty(lectura.Errores);
        Assert.Equal("9780306406157", Assert.Single(lectura.Filas).Codigo);
    }

    [Theory]
    [InlineData("", "Cabecera")]
    [InlineData("Serie,Editorial,Numero\nA,B,1\n", "Cabecera")]
    [InlineData("Serie,Editorial,Numero,Edicion,Otro\nA,B,1,Rústica,x\n", "Cabecera")]
    [InlineData("Serie,Editorial,Numero,Edicion\nA,B,1\n", "Fila")]
    [InlineData("Serie,Editorial,Numero,Edicion\n\"A sin cerrar,B,1,Rústica\n", "Fila")]
    public void Lector_csv_informa_de_cabecera_o_fila_invalida(string csv, string campo)
    {
        var lectura = LectorCsvColeccion.Leer(csv);

        Assert.Empty(lectura.Filas);
        var error = Assert.Single(lectura.Errores);
        Assert.Equal(campo, error.Campo);
        Assert.False(string.IsNullOrWhiteSpace(error.Motivo));
    }

    [Fact]
    public void Lector_csv_rechaza_un_archivo_sin_filas_de_coleccion()
    {
        var lectura = LectorCsvColeccion.Leer("Serie,Editorial,Numero,Edicion\n\n");

        var error = Assert.Single(lectura.Errores);
        Assert.Equal("Fila", error.Campo);
        Assert.Contains("no contiene filas", error.Motivo, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Los_dtos_de_conciliacion_y_cuarentena_son_de_solo_lectura_y_sin_tipos_de_dominio()
    {
        foreach (var tipo in new[]
                 {
                     typeof(ResultadoConciliacion),
                     typeof(FilaCuarentenaDto),
                     typeof(ErrorConciliacion),
                 })
        {
            Assert.True(tipo.IsSealed);
            foreach (var propiedad in tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                AssertSoloLectura(propiedad);
                AssertSinTipoDeDominio(propiedad.PropertyType);
            }
        }
    }

    [Fact]
    public void La_cuarentena_serializada_expone_la_marca_sin_conciliar()
    {
        var fila = new FilaCuarentenaDto(
            Guid.NewGuid(),
            "Serie",
            "Editorial",
            3,
            "Rústica",
            "9780306406157",
            FilaEnCuarentena.MarcaSinConciliar);

        var json = JsonSerializer.Serialize(fila, OpcionesWeb);
        using var documento = JsonDocument.Parse(json);
        var raiz = documento.RootElement;
        var propiedades = raiz.EnumerateObject().Select(propiedad => propiedad.Name).Order().ToArray();

        Assert.Equal(["codigo", "edicion", "editorial", "id", "marca", "numero", "serie"], propiedades);
        Assert.Equal("9780306406157", raiz.GetProperty("codigo").GetString());
        Assert.Equal("sin conciliar", raiz.GetProperty("marca").GetString());
    }

    [Fact]
    public void La_cuarentena_solo_se_expone_para_lectura()
    {
        var metodos = typeof(ICuarentenaReader)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .ToArray();

        var metodo = Assert.Single(metodos);
        Assert.Equal(nameof(ICuarentenaReader.ListarAsync), metodo.Name);
        Assert.True(typeof(Task<IReadOnlyList<FilaCuarentenaDto>>).IsAssignableFrom(metodo.ReturnType));
    }

    private static void AssertError(ErrorConciliacion error, int fila, string campo)
    {
        Assert.Equal(fila, error.Fila);
        Assert.Equal(campo, error.Campo);
        Assert.False(string.IsNullOrWhiteSpace(error.Motivo));
    }

    private static void AssertSoloLectura(PropertyInfo propiedad)
    {
        var setter = propiedad.SetMethod;
        if (setter is null)
        {
            return;
        }

        var esInit = setter.ReturnParameter
            .GetRequiredCustomModifiers()
            .Contains(typeof(IsExternalInit));
        Assert.True(
            esInit,
            $"{propiedad.DeclaringType?.Name}.{propiedad.Name} tiene un setter mutable.");
    }

    private static void AssertSinTipoDeDominio(Type tipo)
    {
        if (tipo.Namespace == "Comicteca.Domain")
        {
            Assert.Fail($"El DTO expone el tipo de dominio {tipo.Name}.");
        }

        if (tipo.IsGenericType)
        {
            foreach (var argumento in tipo.GetGenericArguments())
            {
                AssertSinTipoDeDominio(argumento);
            }
        }
        else if (tipo.IsArray)
        {
            AssertSinTipoDeDominio(tipo.GetElementType()!);
        }
    }

    private static string RaizDelRepositorio()
    {
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null)
        {
            if (File.Exists(Path.Combine(directorio.FullName, "Comicteca.slnx")))
            {
                return directorio.FullName;
            }

            directorio = directorio.Parent;
        }

        throw new InvalidOperationException("No se encontró la raíz del repositorio desde el directorio de pruebas.");
    }
}
