using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

public sealed class BibliotecaDtoTests
{
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Los_dtos_de_lectura_no_tienen_setters_mutables_ni_tipos_del_dominio()
    {
        foreach (var tipo in new[]
        {
            typeof(FichaBibliotecaDto),
            typeof(PaginaDeFichasBibliotecaDto),
            typeof(ResultadoBusquedaBiblioteca),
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
    public void La_ficha_serializada_expone_solo_los_campos_de_lectura_previstos()
    {
        var ficha = new FichaBibliotecaDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Obra",
            Guid.NewGuid(),
            "Colección",
            "Editorial",
            2,
            "Rústica",
            "9780306406157");

        var json = JsonSerializer.Serialize(ficha, OpcionesWeb);
        using var documento = JsonDocument.Parse(json);
        var propiedades = documento.RootElement
            .EnumerateObject()
            .Select(propiedad => propiedad.Name)
            .Order()
            .ToArray();

        Assert.Equal(
            ["codigoEan", "coleccion", "coleccionId", "edicion", "editorial", "id", "numero", "obraId", "titulo"],
            propiedades);
    }

    [Fact]
    public void El_puerto_de_la_biblioteca_solo_declara_lecturas()
    {
        var metodos = typeof(IBibliotecaReader)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .ToArray();

        Assert.Equal(3, metodos.Length);
        Assert.All(metodos, metodo =>
        {
            Assert.True(typeof(Task).IsAssignableFrom(metodo.ReturnType));
            Assert.True(
                metodo.Name.StartsWith("Buscar", StringComparison.Ordinal) ||
                metodo.Name.StartsWith("Obtener", StringComparison.Ordinal));
        });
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

        if (tipo.IsArray)
        {
            AssertSinTipoDeDominio(tipo.GetElementType()!);
        }

        foreach (var argumento in tipo.GetGenericArguments())
        {
            AssertSinTipoDeDominio(argumento);
        }
    }
}

public sealed class ConsultaDeBibliotecaTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Crear_rechaza_numero_no_positivo(int numero)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ConsultaDeBiblioteca.Crear(numero: numero));
    }

    [Theory]
    [InlineData("9780306406158")]
    [InlineData("978-0-306-40615-7")]
    [InlineData("978030640615X")]
    [InlineData("12345")]
    public void Crear_rechaza_codigo_no_normalizado_o_invalido(string codigo)
    {
        Assert.Throws<ArgumentException>(
            () => ConsultaDeBiblioteca.Crear(codigo: codigo));
    }

    [Fact]
    public void Crear_acepta_codigo_ean_normalizado_y_normaliza_pagina_y_por_pagina()
    {
        var consulta = ConsultaDeBiblioteca.Crear(pagina: 0, porPagina: 500, codigo: " 9780306406157 ");

        Assert.Equal(1, consulta.Pagina);
        Assert.Equal(ConsultaDeBiblioteca.PorPaginaMaximo, consulta.PorPagina);
        Assert.Equal("9780306406157", consulta.Codigo);
    }
}

public sealed class EfBibliotecaReaderTests : IDisposable
{
    private readonly string _ruta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-biblioteca-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task La_lectura_de_biblioteca_no_deja_entidades_seguidas()
    {
        var opciones = new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_ruta}")
            .Options;
        await using var db = new ComictecaDbContext(opciones);
        await db.Database.MigrateAsync();

        var biblioteca = new Biblioteca();
        var coleccion = biblioteca.AgregarColeccion(Guid.NewGuid(), "Colección Lectura");
        var obra = biblioteca.AgregarObra(Guid.NewGuid(), coleccion.Id, "Obra Lectura");
        var ficha = biblioteca.AgregarFicha(
            Guid.NewGuid(),
            obra.Id,
            "Editorial Lectura",
            1,
            "Rústica",
            new CodigoEan("9780306406157"));
        db.ColeccionesBiblioteca.Add(coleccion);
        db.ObrasBiblioteca.Add(obra);
        db.FichasBiblioteca.Add(ficha);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var lector = new EfBibliotecaReader(db);
        var pagina = await lector.BuscarAsync(ConsultaDeBiblioteca.Crear(codigo: "9780306406157"));
        var existe = await lector.BuscarConExistenciaAsync(
            ConsultaDeBiblioteca.Crear(codigo: "9780306406157", titulo: "No coincide"));
        var noExiste = await lector.BuscarConExistenciaAsync(ConsultaDeBiblioteca.Crear(codigo: "9783161484100"));
        var encontrada = await lector.ObtenerAsync(ficha.Id);

        Assert.Equal(ficha.Id, Assert.Single(pagina.Fichas).Id);
        Assert.Empty(existe.Pagina.Fichas);
        Assert.True(existe.ExisteCodigo);
        Assert.Empty(noExiste.Pagina.Fichas);
        Assert.False(noExiste.ExisteCodigo);
        Assert.NotNull(encontrada);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_ruta))
        {
            File.Delete(_ruta);
        }
    }
}
