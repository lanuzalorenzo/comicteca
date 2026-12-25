using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Comicteca.Api;
using Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

/// <summary>
/// Pruebas del contrato HTTP de mantenimiento de la Biblioteca, alta desde ficha
/// e importación CSV: códigos de estado, normalización, conflictos y límites.
/// </summary>
public sealed class MantenimientoBibliotecaApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Mantenimiento_y_alta_exigen_autenticacion()
    {
        var anonimo = factory.Anonimo();
        var id = Guid.NewGuid();

        var crear = await anonimo.PostAsJsonAsync(
            "/api/biblioteca/fichas",
            new { coleccion = "C", titulo = "T", editorial = "E" });
        var actualizar = await anonimo.PutAsJsonAsync(
            $"/api/biblioteca/fichas/{id}",
            new { coleccion = "C", titulo = "T", editorial = "E" });
        var borrar = await anonimo.DeleteAsync($"/api/biblioteca/fichas/{id}");
        var importar = await anonimo.PostAsync(
            "/api/biblioteca/importacion",
            new StringContent(string.Empty, Encoding.UTF8, "text/csv"));
        var alta = await anonimo.PostAsync($"/api/biblioteca/fichas/{id}/coleccion", null);

        Assert.Equal(HttpStatusCode.Unauthorized, crear.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, actualizar.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, borrar.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, importar.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, alta.StatusCode);
    }

    [Fact]
    public async Task Crear_ficha_normaliza_isbn10_y_devuelve_created_con_ubicacion()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var titulo = $"Obra Alta {id}";
        var coleccion = $"Colección Alta {id}";

        var respuesta = await cliente.PostAsJsonAsync(
            "/api/biblioteca/fichas",
            new
            {
                coleccion,
                titulo,
                editorial = "Editorial Alta",
                numero = 1,
                edicion = "Rústica",
                codigoEan = "0-8044-2957-x",
            });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var creada = await respuesta.Content.ReadFromJsonAsync<FichaBibliotecaDto>();
        Assert.NotNull(creada);
        Assert.Equal(titulo, creada.Titulo);
        Assert.Equal(coleccion, creada.Coleccion);
        Assert.Equal("Editorial Alta", creada.Editorial);
        Assert.Equal(1, creada.Numero);
        Assert.Equal("Rústica", creada.Edicion);
        Assert.Equal("9780804429573", creada.CodigoEan);
        Assert.Equal($"/api/biblioteca/fichas/{creada.Id}", respuesta.Headers.Location?.OriginalString);

        var leida = await cliente.GetFromJsonAsync<FichaBibliotecaDto>($"/api/biblioteca/fichas/{creada.Id}");
        Assert.Equal(creada, leida);

        var buscada = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?codigo={Uri.EscapeDataString("080442957x")}");
        Assert.NotNull(buscada);
        Assert.Equal(creada, Assert.Single(buscada.Fichas));
    }

    [Fact]
    public async Task Crear_ficha_duplicada_por_ean_o_clave_natural_devuelve_conflict()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var ean = NuevoEan();
        var peticion = new
        {
            coleccion = $"Colección Duplicada {id}",
            titulo = $"Obra Duplicada {id}",
            editorial = "Editorial Duplicada",
            numero = 2,
            edicion = "Cartoné",
            codigoEan = ean,
        };

        var primera = await cliente.PostAsJsonAsync("/api/biblioteca/fichas", peticion);
        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);

        var mismoCodigo = await cliente.PostAsJsonAsync(
            "/api/biblioteca/fichas",
            new
            {
                coleccion = $"Colección Otra {id}",
                titulo = $"Obra Otra {id}",
                editorial = "Editorial Otra",
                numero = 9,
                codigoEan = ean,
            });
        Assert.Equal(HttpStatusCode.Conflict, mismoCodigo.StatusCode);
        var conflictoCodigo = await mismoCodigo.Content.ReadFromJsonAsync<RespuestaConflicto>();
        Assert.NotNull(conflictoCodigo);
        Assert.Contains("código EAN", conflictoCodigo.Mensaje, StringComparison.Ordinal);

        var mismaClave = await cliente.PostAsJsonAsync(
            "/api/biblioteca/fichas",
            new
            {
                coleccion = $"Colección Duplicada {id}",
                titulo = $"Obra Duplicada {id}",
                editorial = "Editorial Duplicada",
                numero = 2,
                edicion = "Cartoné",
            });
        Assert.Equal(HttpStatusCode.Conflict, mismaClave.StatusCode);
        var conflictoFicha = await mismaClave.Content.ReadFromJsonAsync<RespuestaConflicto>();
        Assert.NotNull(conflictoFicha);
        Assert.Contains("misma obra", conflictoFicha.Mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Crear_ficha_invalida_devuelve_400_con_claves_camel_case()
    {
        var cliente = factory.Cliente();

        var incompleta = await cliente.PostAsJsonAsync(
            "/api/biblioteca/fichas",
            new { coleccion = " ", titulo = "", editorial = "", numero = 0 });
        await AssertErrorAsync(incompleta, "coleccion");
        await AssertErrorAsync(incompleta, "titulo");
        await AssertErrorAsync(incompleta, "editorial");
        await AssertErrorAsync(incompleta, "numero");

        var codigoMalo = await cliente.PostAsJsonAsync(
            "/api/biblioteca/fichas",
            new
            {
                coleccion = "Colección Código Malo",
                titulo = "Obra Código Malo",
                editorial = "Editorial Código Malo",
                codigoEan = "9780306406158",
            });
        await AssertErrorAsync(codigoMalo, "codigoEan");

        var camposExtra = await cliente.PostAsJsonAsync(
            "/api/biblioteca/fichas",
            new
            {
                coleccion = "C",
                titulo = "T",
                editorial = "E",
                gratis = true,
            });
        await AssertErrorAsync(camposExtra, "campos");
    }

    [Fact]
    public async Task Actualizar_ficha_actualiza_el_codigo_del_tomo_enlazado_y_detecta_conflictos()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var eanUno = NuevoEan();
        var eanDos = NuevoEan();
        var eanTres = NuevoEan();
        var titulo = $"Obra Edición {id}";
        var editorial = $"Editorial Edición {id}";
        var ficha = await CrearFichaAsync(
            cliente,
            $"Colección Edición {id}",
            titulo,
            editorial,
            1,
            "Rústica",
            eanUno);

        var alta = await cliente.PostAsync($"/api/biblioteca/fichas/{ficha.Id}/coleccion", null);
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var resultadoAlta = await alta.Content.ReadFromJsonAsync<Cliente.ResultadoAltaBibliotecaDto>();
        Assert.NotNull(resultadoAlta);

        var otra = await CrearFichaAsync(
            cliente,
            $"Colección Otra Edición {id}",
            $"Otra Obra Edición {id}",
            "Otra Editorial",
            1,
            null,
            eanDos);

        var actualizada = await cliente.PutAsJsonAsync(
            $"/api/biblioteca/fichas/{ficha.Id}",
            new
            {
                coleccion = $"Colección Edición Cambiada {id}",
                titulo = $"Obra Edición Cambiada {id}",
                editorial = "Editorial Cambiada",
                numero = 3,
                edicion = "Cartoné",
                codigoEan = eanDos,
            });

        Assert.Equal(HttpStatusCode.Conflict, actualizada.StatusCode);

        var correcta = await cliente.PutAsJsonAsync(
            $"/api/biblioteca/fichas/{ficha.Id}",
            new
            {
                coleccion = $"Colección Edición Cambiada {id}",
                titulo = $"Obra Edición Cambiada {id}",
                editorial = "Editorial Cambiada",
                numero = 3,
                edicion = "Cartoné",
                codigoEan = eanTres,
            });
        Assert.Equal(HttpStatusCode.OK, correcta.StatusCode);
        var leida = await correcta.Content.ReadFromJsonAsync<FichaBibliotecaDto>();
        Assert.NotNull(leida);
        Assert.Equal(ficha.Id, leida.Id);
        Assert.Equal(3, leida.Numero);
        Assert.Equal("Cartoné", leida.Edicion);
        Assert.Equal("Editorial Cambiada", leida.Editorial);
        Assert.Equal(eanTres, leida.CodigoEan);

        var serie = await cliente.GetFromJsonAsync<Cliente.SerieDto>($"/api/series/{resultadoAlta.SerieId}");
        Assert.NotNull(serie);
        var tomo = Assert.Single(serie.Tomos);
        Assert.Equal(ficha.Id, tomo.FichaBibliotecaId);
        Assert.Equal(eanTres, tomo.CodigoEan);
        Assert.Equal(3, tomo.Numero);
        Assert.Equal("Cartoné", tomo.Edicion);

        var inexistente = await cliente.PutAsJsonAsync(
            $"/api/biblioteca/fichas/{Guid.NewGuid()}",
            new { coleccion = "C", titulo = "T", editorial = "E" });
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);

        var borrado = await cliente.DeleteAsync($"/api/biblioteca/fichas/{ficha.Id}");
        Assert.Equal(HttpStatusCode.Conflict, borrado.StatusCode);
        var mensaje = await borrado.Content.ReadFromJsonAsync<RespuestaConflicto>();
        Assert.NotNull(mensaje);
        Assert.Contains("vinculada", mensaje.Mensaje, StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.NoContent, (await cliente.DeleteAsync($"/api/biblioteca/fichas/{otra.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"/api/biblioteca/fichas/{otra.Id}")).StatusCode);
    }

    [Fact]
    public async Task Actualizar_solo_el_titulo_en_la_misma_coleccion_conserva_la_coleccion()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var coleccion = $"Colección Título {id}";
        var tituloOriginal = $"Obra Título Original {id}";
        var tituloNuevo = $"Obra Título Nuevo {id}";
        var ficha = await CrearFichaAsync(
            cliente,
            coleccion,
            tituloOriginal,
            "Editorial Título",
            1,
            "Rústica",
            null);

        var respuesta = await cliente.PutAsJsonAsync(
            $"/api/biblioteca/fichas/{ficha.Id}",
            new
            {
                coleccion,
                titulo = tituloNuevo,
                editorial = "Editorial Título",
                numero = 1,
                edicion = "Rústica",
                codigoEan = (string?)null,
            });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var actualizada = await respuesta.Content.ReadFromJsonAsync<Cliente.FichaBibliotecaDto>();
        Assert.NotNull(actualizada);
        Assert.Equal(ficha.ColeccionId, actualizada.ColeccionId);
        Assert.Equal(coleccion, actualizada.Coleccion);
        Assert.Equal(tituloNuevo, actualizada.Titulo);
        Assert.NotEqual(ficha.ObraId, actualizada.ObraId);

        var porTitulo = await cliente.GetFromJsonAsync<Cliente.PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?titulo={Uri.EscapeDataString(tituloNuevo)}");
        Assert.NotNull(porTitulo);
        var encontrada = Assert.Single(porTitulo.Fichas);
        Assert.Equal(ficha.Id, encontrada.Id);
        Assert.Equal(ficha.ColeccionId, encontrada.ColeccionId);
        Assert.Equal(tituloNuevo, encontrada.Titulo);
    }

    [Fact]
    public async Task Alta_desde_ficha_resuelve_la_serie_por_obra_y_editorial_y_bloquea_duplicados()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var titulo = $"Obra Colección {id}";
        var editorial = $"Editorial Colección {id}";
        var peticionSerie = await cliente.PostAsJsonAsync(
            "/api/series",
            new { titulo, editorial });
        Assert.Equal(HttpStatusCode.Created, peticionSerie.StatusCode);
        var serieExistente = await peticionSerie.Content.ReadFromJsonAsync<RespuestaCreada>();
        Assert.NotNull(serieExistente);

        var ficha = await CrearFichaAsync(
            cliente,
            $"Colección Fuente {id}",
            titulo,
            editorial,
            1,
            "Rústica",
            NuevoEan());

        var alta = await cliente.PostAsync($"/api/biblioteca/fichas/{ficha.Id}/coleccion", null);
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var resultado = await alta.Content.ReadFromJsonAsync<Cliente.ResultadoAltaBibliotecaDto>();
        Assert.NotNull(resultado);
        Assert.Equal(serieExistente.Id, resultado.SerieId);
        Assert.NotEqual(Guid.Empty, resultado.TomoId);
        Assert.Equal($"/api/series/{serieExistente.Id}", alta.Headers.Location?.OriginalString);

        var serie = await cliente.GetFromJsonAsync<Cliente.SerieDto>($"/api/series/{serieExistente.Id}");
        Assert.NotNull(serie);
        var tomo = Assert.Single(serie.Tomos);
        Assert.Equal(resultado.TomoId, tomo.Id);
        Assert.Equal(ficha.Id, tomo.FichaBibliotecaId);
        Assert.Equal(1, tomo.Numero);
        Assert.Equal("Rústica", tomo.Edicion);

        var repetida = await cliente.PostAsync($"/api/biblioteca/fichas/{ficha.Id}/coleccion", null);
        Assert.Equal(HttpStatusCode.Conflict, repetida.StatusCode);
        var conflicto = await repetida.Content.ReadFromJsonAsync<RespuestaConflicto>();
        Assert.NotNull(conflicto);
        Assert.Contains("vinculada", conflicto.Mensaje, StringComparison.Ordinal);

        var inexistente = await cliente.PostAsync($"/api/biblioteca/fichas/{Guid.NewGuid()}/coleccion", null);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }

    [Fact]
    public async Task Importacion_por_json_y_csv_crudo_crea_corrige_y_normaliza_el_codigo()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var ean = NuevoEan();
        var conGuiones = $"{ean[..3]}-{ean[3..4]}-{ean[4..10]}-{ean[10..12]}-{ean[12]}";
        var csv =
            "Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan\n" +
            $"Colección Importada {id},Obra Importada {id},Editorial Importada,1,Rústica,{conGuiones}\n" +
            $"Colección Importada {id},Obra Importada {id},Editorial Importada,2,,\n";

        var respuesta = await cliente.PostAsJsonAsync("/api/biblioteca/importacion", new { csv });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var resultado = await respuesta.Content.ReadFromJsonAsync<Cliente.ResultadoImportacionBibliotecaDto>();
        Assert.NotNull(resultado);
        Assert.True(resultado.Importada);
        Assert.Equal(2, resultado.Creadas);
        Assert.Equal(0, resultado.Corregidas);
        Assert.Empty(resultado.Errores);

        var porCodigo = await cliente.GetFromJsonAsync<Cliente.PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?codigo={ean}");
        Assert.NotNull(porCodigo);
        var ficha = Assert.Single(porCodigo.Fichas);
        Assert.Equal($"Obra Importada {id}", ficha.Titulo);

        var repetida = await cliente.PostAsync(
            "/api/biblioteca/importacion",
            new StringContent(csv, Encoding.UTF8, "text/csv"));
        Assert.Equal(HttpStatusCode.OK, repetida.StatusCode);
        var segunda = await repetida.Content.ReadFromJsonAsync<Cliente.ResultadoImportacionBibliotecaDto>();
        Assert.NotNull(segunda);
        Assert.True(segunda.Importada);
        Assert.Equal(0, segunda.Creadas);
        Assert.Equal(2, segunda.Corregidas);
    }

    [Fact]
    public async Task Importacion_invalida_devuelve_400_y_no_escribe_nada()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var tituloValido = $"Obra Atómica {id}";
        var csv =
            "Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan\n" +
            $"Colección Atómica {id},{tituloValido},Editorial Atómica,1,Rústica,\n" +
            $"Colección Atómica {id},Obra Mala {id},Editorial Atómica,2,Rústica,9780306406158\n";

        var respuesta = await cliente.PostAsJsonAsync("/api/biblioteca/importacion", new { csv });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        await AssertErrorAsync(respuesta, "codigoEan");

        var pagina = await cliente.GetFromJsonAsync<PaginaDeFichasBibliotecaDto>(
            $"/api/biblioteca/fichas?titulo={Uri.EscapeDataString(tituloValido)}");
        Assert.NotNull(pagina);
        Assert.Equal(0, pagina.Total);

        var cabecera = await cliente.PostAsync(
            "/api/biblioteca/importacion",
            new StringContent("Otra,Cabecera\nA,B\n", Encoding.UTF8, "text/csv"));
        await AssertErrorAsync(cabecera, "cabecera");

        var array = await cliente.PostAsync(
            "/api/biblioteca/importacion",
            new StringContent("[]", Encoding.UTF8, "application/json"));
        await AssertErrorAsync(array, "datos");

        var extra = await cliente.PostAsJsonAsync(
            "/api/biblioteca/importacion",
            new { csv = string.Empty, sobra = 1 });
        await AssertErrorAsync(extra, "campos");
    }

    [Fact]
    public async Task Importacion_admite_mas_de_16_KB_y_rechaza_mas_de_1_MB()
    {
        var cliente = factory.Cliente();
        var id = Guid.NewGuid().ToString("N");
        var constructor = new StringBuilder("Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan\n");
        for (var i = 1; i <= 260; i++)
        {
            constructor
                .Append("Colección Grande ")
                .Append(id)
                .Append(",Obra Grande ")
                .Append(id)
                .Append(' ')
                .Append(i.ToString("D3", CultureInfo.InvariantCulture))
                .Append(",Editorial Grande,")
                .Append(i.ToString(CultureInfo.InvariantCulture))
                .Append(",Rústica,\n");
        }

        var csv = constructor.ToString();
        Assert.True(csv.Length > LimiteDeCuerpo.Bytes, $"El CSV de prueba mide {csv.Length} bytes.");

        var respuesta = await cliente.PostAsync(
            "/api/biblioteca/importacion",
            new StringContent(csv, Encoding.UTF8, "text/csv"));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var resultado = await respuesta.Content.ReadFromJsonAsync<Cliente.ResultadoImportacionBibliotecaDto>();
        Assert.NotNull(resultado);
        Assert.Equal(260, resultado.Creadas);

        var demasiadoGrande = new StringContent(
            new string('a', (int)LimiteDeCuerpo.BytesConciliacion + 1),
            Encoding.UTF8,
            "text/csv");
        var rechazada = await cliente.PostAsync("/api/biblioteca/importacion", demasiadoGrande);
        var cuerpo = await rechazada.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, rechazada.StatusCode);
        Assert.Contains("1024 KB", cuerpo);

        var conBarra = await cliente.PostAsync(
            "/api/biblioteca/importacion/",
            new StringContent(
                "Coleccion,Titulo,Editorial,Numero,Edicion,CodigoEan\n" +
                $"Colección Barra {id},Obra Barra {id},Editorial Barra,1,, \n",
                Encoding.UTF8,
                "text/csv"));
        Assert.Equal(HttpStatusCode.OK, conBarra.StatusCode);
    }

    private static async Task<FichaBibliotecaDto> CrearFichaAsync(
        HttpClient cliente,
        string coleccion,
        string titulo,
        string editorial,
        int? numero,
        string? edicion,
        string? codigoEan)
    {
        var respuesta = await cliente.PostAsJsonAsync(
            "/api/biblioteca/fichas",
            new { coleccion, titulo, editorial, numero, edicion, codigoEan });
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var creada = await respuesta.Content.ReadFromJsonAsync<FichaBibliotecaDto>();
        Assert.NotNull(creada);
        return creada;
    }

    private static string NuevoEan()
    {
        var cuerpo = "978"
            + Random.Shared.Next(100_000_000, 999_999_999).ToString("D9", CultureInfo.InvariantCulture);
        var suma = 0;
        for (var posicion = 0; posicion < cuerpo.Length; posicion++)
        {
            var digito = cuerpo[posicion] - '0';
            suma += posicion % 2 == 0 ? digito : digito * 3;
        }

        var control = (10 - suma % 10) % 10;
        return cuerpo + control.ToString(CultureInfo.InvariantCulture);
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
