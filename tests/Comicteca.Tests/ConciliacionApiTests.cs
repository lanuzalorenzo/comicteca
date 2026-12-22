using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Comicteca.Api;
using Comicteca.Application;
using Comicteca.Domain;

namespace Comicteca.Tests;

/// <summary>
/// Pruebas del contrato HTTP de conciliación y cuarentena: autenticación,
/// CSV crudo o JSON, cuerpo vacío, errores de validación, resolución por código
/// y por clave natural, cuarentena de solo lectura e idempotencia.
/// </summary>
public sealed class ConciliacionApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string EanLegado = "9780306406157";
    private const string EanIsbn = "9780804429573";
    private const string EanCuarentena = "9783161484100";

    [Fact]
    public async Task La_conciliacion_y_la_cuarentena_exigen_autenticacion()
    {
        var anonimo = factory.Anonimo();

        var conciliacion = await anonimo.PostAsync(
            "/api/conciliacion",
            new StringContent(string.Empty, Encoding.UTF8, "text/plain"));
        var cuarentena = await anonimo.GetAsync("/api/cuarentena");

        Assert.Equal(HttpStatusCode.Unauthorized, conciliacion.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, cuarentena.StatusCode);
    }

    [Fact]
    public async Task Concilia_csv_crudo_por_codigo_isbn_normalizado_sin_cambiar_la_biblioteca()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var tituloFicha = $"Obra ficha {id}";
        var editorialFicha = $"Editorial ficha {id}";
        var serie = $"Serie csv {id}";
        var editorialCsv = $"Editorial csv {id}";
        var fichaId = await factory.CrearFichaBibliotecaAsync(
            numero: 7,
            edicion: "Rústica",
            codigoEan: EanIsbn,
            titulo: tituloFicha,
            editorial: editorialFicha);
        var fichaAntes = await factory.LeerFichaBibliotecaAsync(fichaId);

        var csv =
            "Serie,Editorial,Numero,Edicion,Codigo\n" +
            $"{serie},{editorialCsv},99,Cartoné,080442957x\n";

        var respuesta = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent(csv, Encoding.UTF8, "text/plain"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var resultado = await respuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(resultado);
        Assert.True(resultado.Aplicada);
        Assert.Equal(1, resultado.Filas);
        Assert.Equal(1, resultado.Confirmadas);
        Assert.Equal(1, resultado.Enlazadas);
        Assert.Equal(0, resultado.YaEnlazadas);
        Assert.Equal(0, resultado.SinConciliar);
        Assert.Equal(0, resultado.NuevasEnCuarentena);
        Assert.Empty(resultado.Errores);

        var encontrado = await cliente.GetFromJsonAsync<TomoPorCodigoDto>(
            "/api/tomos/por-codigo/978-0-8044-2957-3");
        Assert.NotNull(encontrado);
        Assert.Equal(serie, encontrado.Serie.Titulo);
        Assert.Equal(editorialCsv, encontrado.Serie.Editorial);
        Assert.Equal(7, encontrado.Tomo.Numero);
        Assert.Equal("Rústica", encontrado.Tomo.Edicion);
        Assert.Equal(EanIsbn, encontrado.Tomo.Codigo);

        Assert.Equal(fichaAntes, await factory.LeerFichaBibliotecaAsync(fichaId));
    }

    [Fact]
    public async Task Concilia_json_por_titulo_editorial_numero_y_repetir_no_duplica()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var titulo = $"Obra json {id}";
        var editorial = $"Editorial json {id}";
        var fichaId = await factory.CrearFichaBibliotecaAsync(
            numero: 2,
            edicion: "Cartoné",
            titulo: titulo,
            editorial: editorial);
        var fichaAntes = await factory.LeerFichaBibliotecaAsync(fichaId);

        var csv =
            "Serie,Editorial,Numero,Edicion\n" +
            $"  {titulo.ToUpperInvariant()}  ,  {editorial.ToUpperInvariant()}  ,2,Cartoné\n";

        var primeraRespuesta = await cliente.PostAsJsonAsync(
            "/api/conciliacion",
            new { csv });
        Assert.Equal(HttpStatusCode.OK, primeraRespuesta.StatusCode);
        var primera = await primeraRespuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(primera);
        Assert.True(primera.Aplicada);
        Assert.Equal(1, primera.Filas);
        Assert.Equal(1, primera.Confirmadas);
        Assert.Equal(1, primera.Enlazadas);
        Assert.Equal(0, primera.YaEnlazadas);

        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            $"/api/series?texto={Uri.EscapeDataString(titulo)}");
        Assert.NotNull(pagina);
        var creada = Assert.Single(pagina.Series);
        var tomo = Assert.Single(creada.Tomos);
        Assert.Equal(fichaId, tomo.FichaBibliotecaId);
        Assert.Equal(2, tomo.Numero);
        Assert.Equal("Cartoné", tomo.Edicion);
        Assert.Null(tomo.CodigoEan);

        var segundaRespuesta = await cliente.PostAsJsonAsync(
            "/api/conciliacion",
            new { csv });
        Assert.Equal(HttpStatusCode.OK, segundaRespuesta.StatusCode);
        var segunda = await segundaRespuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(segunda);
        Assert.True(segunda.Aplicada);
        Assert.Equal(1, segunda.Filas);
        Assert.Equal(1, segunda.Confirmadas);
        Assert.Equal(0, segunda.Enlazadas);
        Assert.Equal(1, segunda.YaEnlazadas);
        Assert.Equal(0, segunda.SinConciliar);
        Assert.Equal(0, segunda.NuevasEnCuarentena);

        var repetida = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            $"/api/series?texto={Uri.EscapeDataString(titulo)}");
        Assert.NotNull(repetida);
        Assert.Equal(1, repetida.Total);
        var mismoTomo = Assert.Single(Assert.Single(repetida.Series).Tomos);
        Assert.Equal(tomo.Id, mismoTomo.Id);
        Assert.Equal(fichaAntes, await factory.LeerFichaBibliotecaAsync(fichaId));
    }

    [Fact]
    public async Task Concilia_herencia_existente_al_enviar_cuerpo_vacio()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var fichaId = await factory.CrearFichaBibliotecaAsync(
            numero: 4,
            edicion: "Rústica",
            codigoEan: EanLegado,
            titulo: $"Obra legado {id}",
            editorial: $"Editorial legado {id}");

        var respuestaSerie = await cliente.PostAsJsonAsync(
            "/api/series",
            new { titulo = $"Serie legado {id}", editorial = $"Editorial legado {id}" });
        Assert.Equal(HttpStatusCode.Created, respuestaSerie.StatusCode);
        var serieId = (await respuestaSerie.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("id")
            .GetGuid();
        var tomoId = await factory.CrearTomoHeredadoConCodigoAsync(serieId, EanLegado);

        var respuesta = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent(string.Empty));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var resultado = await respuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(resultado);
        Assert.True(resultado.Aplicada);
        Assert.Equal(1, resultado.Filas);
        Assert.Equal(1, resultado.Confirmadas);
        Assert.Equal(1, resultado.Enlazadas);
        Assert.Equal(0, resultado.SinConciliar);

        var serie = await cliente.GetFromJsonAsync<SerieDto>($"/api/series/{serieId}");
        Assert.NotNull(serie);
        var tomo = Assert.Single(serie.Tomos);
        Assert.Equal(tomoId, tomo.Id);
        Assert.Equal(fichaId, tomo.FichaBibliotecaId);
        Assert.Equal(4, tomo.Numero);
        Assert.Equal("Rústica", tomo.Edicion);
        Assert.Equal(EanLegado, tomo.CodigoEan);
    }

    [Fact]
    public async Task Cuerpo_vacio_y_json_null_son_conciliaciones_sin_csv()
    {
        var cliente = factory.Cliente();

        var vacio = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent(string.Empty, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, vacio.StatusCode);
        var resultadoVacio = await vacio.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(resultadoVacio);
        Assert.True(resultadoVacio.Aplicada);
        Assert.Equal(0, resultadoVacio.Filas);
        Assert.Equal(0, resultadoVacio.Confirmadas);

        var nulo = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent("null", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, nulo.StatusCode);
        var resultadoNulo = await nulo.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(resultadoNulo);
        Assert.True(resultadoNulo.Aplicada);
        Assert.Equal(0, resultadoNulo.Filas);
    }

    [Fact]
    public async Task No_resueltas_van_a_cuarentena_marcadas_sin_conciliar_y_no_crean_coleccion_ni_biblioteca()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var serie = $"Serie sin ficha {id}";
        var editorial = $"Editorial sin ficha {id}";
        var csv =
            "Serie,Editorial,Numero,Edicion\n" +
            $"{serie},{editorial},1,Rústica\n" +
            $"{serie.ToUpperInvariant()},{editorial.ToUpperInvariant()},1,rústica\n";

        var paginaBibliotecaAntes = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            "/api/biblioteca/fichas");
        var cuarentenaAntes = await cliente.GetFromJsonAsync<List<FilaCuarentenaDto>>("/api/cuarentena");
        Assert.NotNull(paginaBibliotecaAntes);
        Assert.NotNull(cuarentenaAntes);

        var primeraRespuesta = await cliente.PostAsJsonAsync("/api/conciliacion", new { csv });
        Assert.Equal(HttpStatusCode.OK, primeraRespuesta.StatusCode);
        var primera = await primeraRespuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(primera);
        Assert.True(primera.Aplicada);
        Assert.Equal(2, primera.Filas);
        Assert.Equal(0, primera.Confirmadas);
        Assert.Equal(2, primera.SinConciliar);
        Assert.Equal(1, primera.NuevasEnCuarentena);
        Assert.Equal(1, primera.CuarentenaYaExistente);
        Assert.Equal(cuarentenaAntes.Count + 1, primera.CuarentenaTotal);

        var paginaSeries = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            $"/api/series?texto={Uri.EscapeDataString(serie)}");
        Assert.NotNull(paginaSeries);
        Assert.Equal(0, paginaSeries.Total);
        Assert.Empty(paginaSeries.Series);

        var paginaBiblioteca = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?titulo={Uri.EscapeDataString(serie)}");
        Assert.NotNull(paginaBiblioteca);
        Assert.Equal(0, paginaBiblioteca.Total);
        Assert.Equal(paginaBibliotecaAntes.Total, (await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            "/api/biblioteca/fichas"))!.Total);

        var cuarentena = await cliente.GetFromJsonAsync<List<FilaCuarentenaDto>>("/api/cuarentena");
        Assert.NotNull(cuarentena);
        var fila = Assert.Single(cuarentena, actual => string.Equals(actual.Serie, serie, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(serie, fila.Serie);
        Assert.Equal(editorial, fila.Editorial);
        Assert.Equal(1, fila.Numero);
        Assert.Equal("Rústica", fila.Edicion);
        Assert.Equal(FilaEnCuarentena.MarcaSinConciliar, fila.Marca);

        var segundaRespuesta = await cliente.PostAsJsonAsync("/api/conciliacion", new { csv });
        Assert.Equal(HttpStatusCode.OK, segundaRespuesta.StatusCode);
        var segunda = await segundaRespuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(segunda);
        Assert.Equal(2, segunda.Filas);
        Assert.Equal(0, segunda.Confirmadas);
        Assert.Equal(2, segunda.SinConciliar);
        Assert.Equal(0, segunda.NuevasEnCuarentena);
        Assert.Equal(2, segunda.CuarentenaYaExistente);
        Assert.Equal(primera.CuarentenaTotal, segunda.CuarentenaTotal);

        var cuarentenaDespues = await cliente.GetFromJsonAsync<List<FilaCuarentenaDto>>("/api/cuarentena");
        Assert.NotNull(cuarentenaDespues);
        Assert.Single(cuarentenaDespues, actual => string.Equals(actual.Serie, serie, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Cuarentena_conserva_el_codigo_y_retira_la_fila_al_resolverla()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var serie = $"Serie cuarentena código {id}";
        var seriePendiente = $"Serie pendiente código {id}";
        var editorial = $"Editorial cuarentena código {id}";
        var csv =
            "Serie,Editorial,Numero,Edicion,Codigo\n" +
            $"{serie},{editorial},1,Rústica,{EanCuarentena}\n" +
            $"{seriePendiente},{editorial},2,Cartoné,\n";

        var primeraRespuesta = await cliente.PostAsJsonAsync("/api/conciliacion", new { csv });
        Assert.Equal(HttpStatusCode.OK, primeraRespuesta.StatusCode);
        var primera = await primeraRespuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(primera);
        Assert.True(primera.Aplicada);
        Assert.Equal(2, primera.Filas);
        Assert.Equal(2, primera.SinConciliar);
        Assert.Equal(2, primera.NuevasEnCuarentena);
        Assert.Equal(0, primera.CuarentenaYaExistente);

        var cuarentenaPrimera = await cliente.GetFromJsonAsync<List<FilaCuarentenaDto>>("/api/cuarentena");
        Assert.NotNull(cuarentenaPrimera);
        var enCuarentena = Assert.Single(cuarentenaPrimera, actual => actual.Serie == serie);
        Assert.Equal(editorial, enCuarentena.Editorial);
        Assert.Equal(1, enCuarentena.Numero);
        Assert.Equal("Rústica", enCuarentena.Edicion);
        Assert.Equal(EanCuarentena, enCuarentena.Codigo);
        Assert.Equal(FilaEnCuarentena.MarcaSinConciliar, enCuarentena.Marca);
        Assert.Single(cuarentenaPrimera, actual => actual.Serie == seriePendiente);

        await factory.CrearFichaBibliotecaAsync(
            numero: 1,
            edicion: "Rústica",
            codigoEan: EanCuarentena,
            titulo: serie,
            editorial: editorial);

        var segundaRespuesta = await cliente.PostAsJsonAsync("/api/conciliacion", new { csv });
        Assert.Equal(HttpStatusCode.OK, segundaRespuesta.StatusCode);
        var segunda = await segundaRespuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(segunda);
        Assert.True(segunda.Aplicada);
        Assert.Equal(2, segunda.Filas);
        Assert.Equal(1, segunda.Confirmadas);
        Assert.Equal(1, segunda.Enlazadas);
        Assert.Equal(0, segunda.YaEnlazadas);
        Assert.Equal(1, segunda.SinConciliar);
        Assert.Equal(0, segunda.NuevasEnCuarentena);
        Assert.Equal(1, segunda.CuarentenaYaExistente);
        Assert.Equal(primera.CuarentenaTotal - 1, segunda.CuarentenaTotal);

        var cuarentenaSegunda = await cliente.GetFromJsonAsync<List<FilaCuarentenaDto>>("/api/cuarentena");
        Assert.NotNull(cuarentenaSegunda);
        Assert.DoesNotContain(cuarentenaSegunda, actual => actual.Serie == serie);
        Assert.Single(cuarentenaSegunda, actual => actual.Serie == seriePendiente);

        var terceraRespuesta = await cliente.PostAsJsonAsync("/api/conciliacion", new { csv });
        Assert.Equal(HttpStatusCode.OK, terceraRespuesta.StatusCode);
        var tercera = await terceraRespuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(tercera);
        Assert.True(tercera.Aplicada);
        Assert.Equal(2, tercera.Filas);
        Assert.Equal(1, tercera.Confirmadas);
        Assert.Equal(0, tercera.Enlazadas);
        Assert.Equal(1, tercera.YaEnlazadas);
        Assert.Equal(1, tercera.SinConciliar);
        Assert.Equal(0, tercera.NuevasEnCuarentena);
        Assert.Equal(1, tercera.CuarentenaYaExistente);
        Assert.Equal(segunda.CuarentenaTotal, tercera.CuarentenaTotal);

        var cuarentenaTercera = await cliente.GetFromJsonAsync<List<FilaCuarentenaDto>>("/api/cuarentena");
        Assert.NotNull(cuarentenaTercera);
        Assert.DoesNotContain(cuarentenaTercera, actual => actual.Serie == serie);
        Assert.Single(cuarentenaTercera, actual => actual.Serie == seriePendiente);

        var pagina = await cliente.GetFromJsonAsync<PaginaDeSeriesDto>(
            $"/api/series?texto={Uri.EscapeDataString(serie)}");
        Assert.NotNull(pagina);
        Assert.Equal(1, pagina.Total);
        Assert.Single(Assert.Single(pagina.Series).Tomos);
    }

    [Fact]
    public async Task Concilia_csv_mayor_de_16_KB_y_rechaza_el_que_supera_1_MB()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var constructor = new StringBuilder("Serie,Editorial,Numero,Edicion\n");
        for (var i = 0; i < 450; i++)
        {
            constructor
                .Append("Serie grande ")
                .Append(id)
                .Append(' ')
                .Append(i.ToString("D3", CultureInfo.InvariantCulture))
                .Append(",Editorial grande,1,Rústica\n");
        }

        var csv = constructor.ToString();
        Assert.True(csv.Length > LimiteDeCuerpo.Bytes, $"El CSV de prueba mide {csv.Length} bytes.");

        var respuesta = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent(csv, Encoding.UTF8, "text/csv"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var resultado = await respuesta.Content.ReadFromJsonAsync<ResultadoConciliacion>();
        Assert.NotNull(resultado);
        Assert.True(resultado.Aplicada);
        Assert.Equal(450, resultado.Filas);
        Assert.Equal(450, resultado.SinConciliar);
        Assert.Equal(450, resultado.NuevasEnCuarentena);

        var demasiadoGrande = new StringContent(
            new string('a', (int)LimiteDeCuerpo.BytesConciliacion + 1),
            Encoding.UTF8,
            "text/csv");
        var rechazada = await cliente.PostAsync("/api/conciliacion", demasiadoGrande);
        var cuerpo = await rechazada.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, rechazada.StatusCode);
        Assert.Contains("1024 KB", cuerpo);

        // El límite de 1 MB también aplica con la barra final que el enrutado
        // acepta como la misma ruta; si no, el middleware devolvería 413.
        var conBarra = await cliente.PostAsync(
            "/api/conciliacion/",
            new StringContent(csv, Encoding.UTF8, "text/csv"));

        Assert.Equal(HttpStatusCode.OK, conBarra.StatusCode);
    }

    [Fact]
    public async Task Peticiones_invalidas_devuelven_400_con_el_campo_y_no_escriben()
    {
        var cliente = factory.Cliente();
        var cuarentenaAntes = await cliente.GetFromJsonAsync<List<FilaCuarentenaDto>>("/api/cuarentena");
        Assert.NotNull(cuarentenaAntes);

        var jsonRoto = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent("{no", Encoding.UTF8, "application/json"));
        await AssertErrorAsync(jsonRoto, "datos");

        var jsonArray = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent("[]", Encoding.UTF8, "application/json"));
        await AssertErrorAsync(jsonArray, "datos");

        var camposExtra = await cliente.PostAsJsonAsync(
            "/api/conciliacion",
            new { csv = string.Empty, extra = 1 });
        await AssertErrorAsync(camposExtra, "campos");

        var csvDuplicado = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent(
                "{\"csv\":\"Serie,Editorial,Numero,Edicion\\n\",\"CSV\":\"otro\"}",
                Encoding.UTF8,
                "application/json"));
        await AssertErrorAsync(csvDuplicado, "csv");

        var csvNoTexto = await cliente.PostAsJsonAsync(
            "/api/conciliacion",
            new { csv = 3 });
        await AssertErrorAsync(csvNoTexto, "csv");

        var cabecera = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent("Serie,Editorial\nA,B\n", Encoding.UTF8, "text/csv"));
        await AssertErrorAsync(cabecera, "cabecera");

        var columnas = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent(
                "Serie,Editorial,Numero,Edicion\nA,B,1\n",
                Encoding.UTF8,
                "text/csv"));
        await AssertErrorAsync(columnas, "fila");

        var codigo = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent(
                "Serie,Editorial,Numero,Edicion,Codigo\nA,B,1,Rústica,12345\n",
                Encoding.UTF8,
                "text/csv"));
        await AssertErrorAsync(codigo, "codigo");

        var numero = await cliente.PostAsync(
            "/api/conciliacion",
            new StringContent(
                "Serie,Editorial,Numero,Edicion\nA,B,0,Rústica\n",
                Encoding.UTF8,
                "text/csv"));
        await AssertErrorAsync(numero, "numero");

        var cuarentenaDespues = await cliente.GetFromJsonAsync<List<FilaCuarentenaDto>>("/api/cuarentena");
        Assert.NotNull(cuarentenaDespues);
        Assert.Equal(cuarentenaAntes.Count, cuarentenaDespues.Count);
    }

    private static async Task AssertErrorAsync(HttpResponseMessage respuesta, string campo)
    {
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var json = await respuesta.Content.ReadAsStringAsync();
        using var documento = JsonDocument.Parse(json);
        var errores = documento.RootElement.GetProperty("errors").GetProperty(campo);
        Assert.Equal(JsonValueKind.Array, errores.ValueKind);
        Assert.False(string.IsNullOrWhiteSpace(errores[0].GetString()));
    }
}
