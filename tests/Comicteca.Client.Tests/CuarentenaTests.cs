using System.Text.Json;

namespace Comicteca.Client.Tests;

public sealed class CuarentenaTests
{
    private static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static FilaCuarentenaDto Fila(
        int? numero = 2,
        string? edicion = "Integral",
        string? codigo = "9780306406157",
        string? marca = "sin conciliar") =>
        new(Id, "Serie", "Editorial", numero, edicion, codigo, marca ?? string.Empty);

    [Fact]
    public void La_ruta_de_cuarentena_es_la_del_contrato()
    {
        Assert.Equal("api/cuarentena", ApiRutas.Cuarentena);
    }

    [Fact]
    public void La_respuesta_del_servidor_se_lee_con_el_contrato_del_cliente()
    {
        const string json = """
            [
              {
                "id": "11111111-1111-1111-1111-111111111111",
                "serie": "Serie con código",
                "editorial": "Editorial",
                "numero": 2,
                "edicion": "Integral",
                "codigo": "9780306406157",
                "marca": "sin conciliar"
              },
              {
                "id": "22222222-2222-2222-2222-222222222222",
                "serie": "Serie sin código",
                "editorial": "Otra editorial",
                "numero": null,
                "edicion": null,
                "codigo": null,
                "marca": "sin conciliar"
              }
            ]
            """;

        var filas = JsonSerializer.Deserialize(json, Formato.Cuarentena);

        Assert.NotNull(filas);
        Assert.Equal(2, filas.Length);
        Assert.Equal(Id, filas[0].Id);
        Assert.Equal("Serie con código", filas[0].Serie);
        Assert.Equal(2, filas[0].Numero);
        Assert.Equal("Integral", filas[0].Edicion);
        Assert.Equal("9780306406157", filas[0].Codigo);
        Assert.Equal("sin conciliar", filas[0].Marca);
        Assert.Null(filas[1].Numero);
        Assert.Null(filas[1].Edicion);
        Assert.Null(filas[1].Codigo);
    }

    [Fact]
    public void La_marca_vacia_se_muestra_como_sin_conciliar()
    {
        Assert.Equal("sin conciliar", Cuarentena.Marca(Fila(marca: " ")));
        Assert.Equal("sin conciliar", Cuarentena.Marca(Fila(marca: null)));
        Assert.Equal("sin conciliar", Cuarentena.Marca(Fila(marca: "  sin conciliar  ")));
        Assert.Equal("otra", Cuarentena.Marca(Fila(marca: " otra ")));
    }

    [Fact]
    public void El_resumen_cuenta_las_filas_sin_conciliar()
    {
        Assert.Equal("0 filas sin conciliar", Cuarentena.Resumen(0));
        Assert.Equal("1 fila sin conciliar", Cuarentena.Resumen(1));
        Assert.Equal("2 filas sin conciliar", Cuarentena.Resumen(2));
    }

    [Fact]
    public void El_detalle_muestra_editorial_numero_y_edicion_si_la_hay()
    {
        Assert.Equal("Editorial · N.º 2 · Integral", Cuarentena.Detalle(Fila()));
        Assert.Equal("Editorial · N.º 2", Cuarentena.Detalle(Fila(edicion: null)));
        Assert.Equal("Editorial · N.º 2", Cuarentena.Detalle(Fila(edicion: "  ")));
        Assert.Equal("Editorial · Sin número", Cuarentena.Detalle(Fila(numero: null, edicion: null)));
    }

    [Fact]
    public void El_codigo_solo_se_muestra_si_lo_trae()
    {
        Assert.Equal("N.º 2", Cuarentena.Numero(Fila()));
        Assert.Equal("Sin número", Cuarentena.Numero(Fila(numero: null)));
        Assert.Equal("Código: 9780306406157", Cuarentena.Codigo(Fila()));
        Assert.Equal(string.Empty, Cuarentena.Codigo(Fila(codigo: null)));
        Assert.Equal(string.Empty, Cuarentena.Codigo(Fila(codigo: "   ")));
    }

    [Fact]
    public void Los_mensajes_compartidos_no_estan_vacios()
    {
        Assert.NotEmpty(Cuarentena.Titulo);
        Assert.NotEmpty(Cuarentena.Subtitulo);
        Assert.Contains("solo lectura", Cuarentena.Subtitulo, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("colección", Cuarentena.Ayuda, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Biblioteca", Cuarentena.Ayuda, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(Cuarentena.Cargando);
        Assert.NotEmpty(Cuarentena.SinSesion);
        Assert.NotEmpty(Cuarentena.Error);
        Assert.NotEmpty(Cuarentena.Reintentar);
        Assert.NotEmpty(Cuarentena.TextoVacio);
        Assert.NotEmpty(Cuarentena.VolverColeccion);
    }
}
