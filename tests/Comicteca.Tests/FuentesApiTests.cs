using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Comicteca.Application;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Comicteca.Tests;

/// <summary>
/// Contrato HTTP de fuentes externas, sincronización, conflictos, mapeos y
/// procedencia con configuración local sintética y descargador en memoria:
/// sin red, sin fuentes reales y sin secretos.
/// </summary>
public sealed class FuentesApiTests
{
    private const string UrlFuente = "https://origen.example.test/catalogo";
    private const string TokenSintetico = "token-sintetico-de-prueba";
    private const string EanUno = "9780306406157";

    private sealed class DescargadorFalso : IDescargadorFuente
    {
        public Func<Uri, FuenteExternaConfig, DescargaFuente>? Respuesta { get; set; }

        public List<Uri> UrlPedidas { get; } = [];

        public Task<DescargaFuente> DescargarAsync(
            Uri url,
            FuenteExternaConfig fuente,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            UrlPedidas.Add(url);
            if (Respuesta is null)
            {
                throw new InvalidOperationException("La prueba no preparó una respuesta de fuente.");
            }

            return Task.FromResult(Respuesta(url, fuente));
        }
    }

    private sealed class ApiFuentesFactory : ApiFactory
    {
        public DescargadorFalso Descargador { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, configuracion) =>
            {
                configuracion.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FuentesExternas:Fuentes:0:Alias"] = "fuente-uno",
                    ["FuentesExternas:Fuentes:0:Formato"] = "api-json",
                    ["FuentesExternas:Fuentes:0:Url"] = UrlFuente,
                    ["FuentesExternas:Fuentes:0:RutaElementos"] = "elementos",
                    ["FuentesExternas:Fuentes:0:Token"] = TokenSintetico,
                });
            });
            builder.ConfigureTestServices(servicios =>
            {
                servicios.RemoveAll<IDescargadorFuente>();
                servicios.AddSingleton<IDescargadorFuente>(Descargador);
            });
        }

        public void Responder(string contenido, string tipo = "application/json")
        {
            Descargador.Respuesta = (url, _) => new DescargaFuente(contenido, tipo, url);
        }
    }

    private static string JsonPropuesta(
        string identificador = "ext-1",
        string edicion = "Rustica",
        string codigo = EanUno) =>
        $$"""
        {
          "elementos": [
            {
              "identificador": "{{identificador}}",
              "url": "https://origen.example.test/producto/{{identificador}}",
              "coleccion": "Coleccion Uno",
              "titulo": "Obra Uno",
              "editorial": "Editorial Uno",
              "numero": 1,
              "edicion": "{{edicion}}",
              "codigo": "{{codigo}}"
            }
          ]
        }
        """;

    [Fact]
    public async Task Las_rutas_de_fuentes_exigen_autenticacion()
    {
        using var factory = new ApiFuentesFactory();
        var anonimo = factory.Anonimo();
        var id = Guid.NewGuid();

        var respuestas = new List<HttpResponseMessage>
        {
            await anonimo.GetAsync("/api/fuentes"),
            await anonimo.PostAsJsonAsync("/api/fuentes/sincronizar", new { alias = "fuente-uno" }),
            await anonimo.GetAsync("/api/fuentes/ejecuciones"),
            await anonimo.GetAsync("/api/fuentes/conflictos"),
            await anonimo.PostAsJsonAsync(
                $"/api/fuentes/conflictos/{id}/resolver",
                new { accion = "descartar" }),
            await anonimo.DeleteAsync($"/api/fuentes/mapeos/{id}"),
            await anonimo.GetAsync($"/api/biblioteca/fichas/{id}/procedencia"),
        };

        Assert.All(respuestas, respuesta => Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode));
    }

    [Fact]
    public async Task Listar_fuentes_muestra_el_alias_y_la_configuracion_sin_url_ni_token()
    {
        using var factory = new ApiFuentesFactory();
        var cliente = factory.Cliente();

        var respuesta = await cliente.GetAsync("/api/fuentes");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var json = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain(UrlFuente, json, StringComparison.Ordinal);
        Assert.DoesNotContain(TokenSintetico, json, StringComparison.Ordinal);

        using var documento = JsonDocument.Parse(json);
        var fuente = Assert.Single(documento.RootElement.EnumerateArray());
        Assert.Equal("fuente-uno", fuente.GetProperty("alias").GetString());
        Assert.Equal("api-json", fuente.GetProperty("formato").GetString());
        Assert.True(fuente.GetProperty("activa").GetBoolean());
        Assert.True(fuente.GetProperty("configurada").GetBoolean());
        Assert.Equal("desconocida", fuente.GetProperty("ultimoEstado").GetString());
        Assert.Equal(JsonValueKind.Null, fuente.GetProperty("ultimaSincronizacionUtc").ValueKind);
    }

    [Fact]
    public async Task Sincronizar_exige_alias_conocido_y_rechaza_campos_extra()
    {
        using var factory = new ApiFuentesFactory();
        factory.Responder(JsonPropuesta());
        var cliente = factory.Cliente();

        var extra = await cliente.PostAsJsonAsync(
            "/api/fuentes/sincronizar",
            new { alias = "fuente-uno", campoExtra = true });
        await AssertErrorAsync(extra, "campos");

        var inexistente = await cliente.PostAsJsonAsync(
            "/api/fuentes/sincronizar",
            new { alias = "no-existe" });
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);

        using var sinFuentes = new ApiFactory();
        var sinConfiguracion = await sinFuentes.Cliente().PostAsJsonAsync(
            "/api/fuentes/sincronizar",
            new { });
        await AssertErrorAsync(sinConfiguracion, "fuentes");
    }

    [Fact]
    public async Task Sincronizar_una_fuente_valida_crea_la_ficha_y_registra_procedencia()
    {
        using var factory = new ApiFuentesFactory();
        factory.Responder(JsonPropuesta());
        var cliente = factory.Cliente();

        var respuesta = await cliente.PostAsJsonAsync(
            "/api/fuentes/sincronizar",
            new { alias = " fuente-uno " });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var resultado = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var ejecucion = Assert.Single(resultado.RootElement.GetProperty("ejecuciones").EnumerateArray());
        Assert.Equal("fuente-uno", ejecucion.GetProperty("aliasFuente").GetString());
        Assert.Equal("correcta", ejecucion.GetProperty("estado").GetString());
        Assert.Equal(1, ejecucion.GetProperty("leidos").GetInt32());
        Assert.Equal(1, ejecucion.GetProperty("nuevas").GetInt32());
        Assert.Equal(0, ejecucion.GetProperty("conflictosCreados").GetInt32());
        Assert.Single(factory.Descargador.UrlPedidas);
        Assert.Equal(UrlFuente, factory.Descargador.UrlPedidas[0].ToString());

        var fuentes = await cliente.GetFromJsonAsync<JsonElement>("/api/fuentes");
        var fuente = Assert.Single(fuentes.EnumerateArray());
        Assert.Equal("correcta", fuente.GetProperty("ultimoEstado").GetString());
        Assert.NotEqual(JsonValueKind.Null, fuente.GetProperty("ultimaSincronizacionUtc").ValueKind);

        var ejecuciones = await cliente.GetFromJsonAsync<JsonElement>(
            "/api/fuentes/ejecuciones?alias=FUENTE-UNO&limite=1");
        var listada = Assert.Single(ejecuciones.EnumerateArray());
        Assert.Equal(ejecucion.GetProperty("id").GetGuid(), listada.GetProperty("id").GetGuid());

        var pagina = await cliente.GetFromJsonAsync<JsonElement>(
            $"/api/biblioteca/fichas?codigo={EanUno}");
        var ficha = Assert.Single(pagina.GetProperty("fichas").EnumerateArray());
        var fichaId = ficha.GetProperty("id").GetGuid();

        var procedencia = await cliente.GetFromJsonAsync<JsonElement>(
            $"/api/biblioteca/fichas/{fichaId}/procedencia");
        Assert.Equal(fichaId, procedencia.GetProperty("fichaBibliotecaId").GetGuid());
        Assert.True(procedencia.GetProperty("tieneCodigoEan").GetBoolean());
        Assert.Empty(procedencia.GetProperty("camposCorregidos").EnumerateArray());
        var mapeo = Assert.Single(procedencia.GetProperty("mapeos").EnumerateArray());
        Assert.Equal("fuente-uno", mapeo.GetProperty("aliasFuente").GetString());
        Assert.Equal("ext-1", mapeo.GetProperty("identificadorExterno").GetString());
        Assert.Equal("https://origen.example.test/producto/ext-1", mapeo.GetProperty("urlOrigen").GetString());
        Assert.False(mapeo.GetProperty("obsoleta").GetBoolean());
        Assert.NotEmpty(mapeo.GetProperty("huella").GetString()!);
    }

    [Fact]
    public async Task Sincronizar_con_json_invalido_registra_la_ejecucion_con_error()
    {
        using var factory = new ApiFuentesFactory();
        factory.Responder("esto no es json");
        var cliente = factory.Cliente();

        var respuesta = await cliente.PostAsJsonAsync("/api/fuentes/sincronizar", new { });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var ejecucion = Assert.Single(documento.RootElement.GetProperty("ejecuciones").EnumerateArray());
        Assert.Equal("conError", ejecucion.GetProperty("estado").GetString());
        Assert.Equal("La fuente externa no devolvió JSON válido.", ejecucion.GetProperty("mensajeError").GetString());
        Assert.Equal(0, ejecucion.GetProperty("nuevas").GetInt32());

        var fuentes = await cliente.GetFromJsonAsync<JsonElement>("/api/fuentes");
        var fuente = Assert.Single(fuentes.EnumerateArray());
        Assert.Equal("conError", fuente.GetProperty("ultimoEstado").GetString());
        Assert.Equal("La fuente externa no devolvió JSON válido.", fuente.GetProperty("ultimoError").GetString());
    }

    [Fact]
    public async Task Los_conflictos_se_listan_por_estado_y_se_resuelven_una_sola_vez()
    {
        using var factory = new ApiFuentesFactory();
        factory.Responder(JsonPropuesta());
        var cliente = factory.Cliente();
        var sincronizacion = await cliente.PostAsJsonAsync("/api/fuentes/sincronizar", new { });
        Assert.Equal(HttpStatusCode.OK, sincronizacion.StatusCode);

        factory.Responder(JsonPropuesta(edicion: "Cartone"));
        var cambio = await cliente.PostAsJsonAsync("/api/fuentes/sincronizar", new { });
        Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);
        using (var documento = JsonDocument.Parse(await cambio.Content.ReadAsStringAsync()))
        {
            var ejecucion = Assert.Single(documento.RootElement.GetProperty("ejecuciones").EnumerateArray());
            Assert.Equal(1, ejecucion.GetProperty("conflictosCreados").GetInt32());
        }

        var estadoInvalido = await cliente.GetAsync("/api/fuentes/conflictos?estado=raro");
        await AssertErrorAsync(estadoInvalido, "estado");

        var pendientes = await cliente.GetFromJsonAsync<JsonElement>("/api/fuentes/conflictos");
        var conflicto = Assert.Single(pendientes.EnumerateArray());
        var conflictoId = conflicto.GetProperty("id").GetGuid();
        Assert.Equal("cambioPropuesto", conflicto.GetProperty("tipo").GetString());
        Assert.Equal("pendiente", conflicto.GetProperty("estado").GetString());
        Assert.Equal("Cartone", conflicto.GetProperty("edicion").GetString());
        Assert.NotEqual(Guid.Empty, conflicto.GetProperty("fichaBibliotecaId").GetGuid());

        var accionInvalida = await cliente.PostAsJsonAsync(
            $"/api/fuentes/conflictos/{conflictoId}/resolver",
            new { accion = "inventada" });
        await AssertErrorAsync(accionInvalida, "accion");

        var accionFaltante = await cliente.PostAsJsonAsync(
            $"/api/fuentes/conflictos/{conflictoId}/resolver",
            new { });
        await AssertErrorAsync(accionFaltante, "accion");

        var campoExtra = await cliente.PostAsJsonAsync(
            $"/api/fuentes/conflictos/{conflictoId}/resolver",
            new { accion = "descartar", extra = 1 });
        await AssertErrorAsync(campoExtra, "campos");

        var noEncontrado = await cliente.PostAsJsonAsync(
            $"/api/fuentes/conflictos/{Guid.NewGuid()}/resolver",
            new { accion = "descartar" });
        Assert.Equal(HttpStatusCode.NotFound, noEncontrado.StatusCode);

        var resuelto = await cliente.PostAsJsonAsync(
            $"/api/fuentes/conflictos/{conflictoId}/resolver",
            new { accion = "descartar" });
        Assert.Equal(HttpStatusCode.OK, resuelto.StatusCode);
        using (var documento = JsonDocument.Parse(await resuelto.Content.ReadAsStringAsync()))
        {
            Assert.Equal("descartado", documento.RootElement.GetProperty("estado").GetString());
            Assert.Equal("descartar", documento.RootElement.GetProperty("accionResolucion").GetString());
            Assert.NotEqual(JsonValueKind.Null, documento.RootElement.GetProperty("fechaResolucionUtc").ValueKind);
        }

        var repetido = await cliente.PostAsJsonAsync(
            $"/api/fuentes/conflictos/{conflictoId}/resolver",
            new { accion = "descartar" });
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        using (var documento = JsonDocument.Parse(await repetido.Content.ReadAsStringAsync()))
        {
            Assert.False(string.IsNullOrWhiteSpace(documento.RootElement.GetProperty("mensaje").GetString()));
        }

        var todos = await cliente.GetFromJsonAsync<JsonElement>("/api/fuentes/conflictos?estado=todos");
        Assert.Equal(conflictoId, Assert.Single(todos.EnumerateArray()).GetProperty("id").GetGuid());
        var descartados = await cliente.GetFromJsonAsync<JsonElement>(
            "/api/fuentes/conflictos?estado=descartado");
        Assert.Equal(conflictoId, Assert.Single(descartados.EnumerateArray()).GetProperty("id").GetGuid());
        var nuevamentePendientes = await cliente.GetFromJsonAsync<JsonElement>(
            "/api/fuentes/conflictos?estado=pendiente");
        Assert.Empty(nuevamentePendientes.EnumerateArray());
    }

    [Fact]
    public async Task Retirar_un_mapeo_lo_quita_de_la_procedencia()
    {
        using var factory = new ApiFuentesFactory();
        factory.Responder(JsonPropuesta());
        var cliente = factory.Cliente();
        var sincronizacion = await cliente.PostAsJsonAsync("/api/fuentes/sincronizar", new { });
        Assert.Equal(HttpStatusCode.OK, sincronizacion.StatusCode);

        var pagina = await cliente.GetFromJsonAsync<JsonElement>(
            $"/api/biblioteca/fichas?codigo={EanUno}");
        var fichaId = Assert.Single(pagina.GetProperty("fichas").EnumerateArray()).GetProperty("id").GetGuid();
        var procedencia = await cliente.GetFromJsonAsync<JsonElement>(
            $"/api/biblioteca/fichas/{fichaId}/procedencia");
        var mapeoId = Assert.Single(procedencia.GetProperty("mapeos").EnumerateArray())
            .GetProperty("id")
            .GetGuid();

        var retirado = await cliente.DeleteAsync($"/api/fuentes/mapeos/{mapeoId}");
        Assert.Equal(HttpStatusCode.NoContent, retirado.StatusCode);

        var otraVez = await cliente.DeleteAsync($"/api/fuentes/mapeos/{mapeoId}");
        Assert.Equal(HttpStatusCode.NotFound, otraVez.StatusCode);

        var despues = await cliente.GetFromJsonAsync<JsonElement>(
            $"/api/biblioteca/fichas/{fichaId}/procedencia");
        Assert.Empty(despues.GetProperty("mapeos").EnumerateArray());

        var inexistente = await cliente.GetAsync(
            $"/api/biblioteca/fichas/{Guid.NewGuid()}/procedencia");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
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
