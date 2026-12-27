using Comicteca.Api;
using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.Extensions.Configuration;

namespace Comicteca.Tests;

/// <summary>
/// Invariantes de procedencia, textos del contrato, huellas y configuración
/// local de fuentes externas, sin red ni datos reales.
/// </summary>
public sealed class ProcedenciaTests
{
    private const string EanUno = "9780306406157";
    private const string EanDos = "4006381333931";

    [Fact]
    public void FuenteCatalogo_normaliza_alias_y_registra_estados()
    {
        var id = Guid.NewGuid();
        var fuente = new FuenteCatalogo(id, "  Fuente-Uno ", FormatoFuenteExterna.ApiJson);

        Assert.Equal(id, fuente.Id);
        Assert.Equal("fuente-uno", fuente.Alias);
        Assert.Equal(FormatoFuenteExterna.ApiJson, fuente.Formato);
        Assert.True(fuente.Activa);
        Assert.Equal(EstadoFuenteExterna.Desconocida, fuente.UltimoEstado);
        Assert.Null(fuente.UltimaSincronizacionUtc);

        var fecha = new DateTime(2026, 12, 26, 10, 30, 0, DateTimeKind.Utc);
        fuente.RegistrarError(fecha, new string('x', 600));
        Assert.Equal(EstadoFuenteExterna.ConError, fuente.UltimoEstado);
        Assert.Equal(FuenteCatalogo.ErrorMaximo, fuente.UltimoError!.Length);
        Assert.Equal(fecha, fuente.UltimaSincronizacionUtc);
        Assert.Null(fuente.UltimaSincronizacionCorrectaUtc);

        fuente.RegistrarCorrecta(fecha.AddMinutes(5));
        Assert.Equal(EstadoFuenteExterna.Correcta, fuente.UltimoEstado);
        Assert.Null(fuente.UltimoError);
        Assert.Equal(fecha.AddMinutes(5), fuente.UltimaSincronizacionCorrectaUtc);

        fuente.ActualizarConfiguracion(FormatoFuenteExterna.FeedJson, activa: false);
        Assert.Equal(FormatoFuenteExterna.FeedJson, fuente.Formato);
        Assert.False(fuente.Activa);

        Assert.Throws<ArgumentException>(() => new FuenteCatalogo(Guid.Empty, "a", FormatoFuenteExterna.ApiJson));
        Assert.Throws<ArgumentException>(() => new FuenteCatalogo(Guid.NewGuid(), " ", FormatoFuenteExterna.ApiJson));
        Assert.Throws<ArgumentException>(() => new FuenteCatalogo(
            Guid.NewGuid(),
            new string('a', FuenteCatalogo.AliasMaximo + 1),
            FormatoFuenteExterna.ApiJson));
    }

    [Fact]
    public void MapeoExterno_normaliza_url_huella_y_marca_obsoleta()
    {
        var fichaId = Guid.NewGuid();
        var fecha = new DateTime(2026, 12, 26, 9, 0, 0, DateTimeKind.Utc);
        var mapeo = new MapeoExterno(
            Guid.NewGuid(),
            fichaId,
            " Fuente-Uno ",
            " ext-1 ",
            " https://origen.example.test/p/1 ",
            " abc123 ",
            fecha);

        Assert.Equal(fichaId, mapeo.FichaBibliotecaId);
        Assert.Equal("fuente-uno", mapeo.AliasFuente);
        Assert.Equal("ext-1", mapeo.IdentificadorExterno);
        Assert.Equal("https://origen.example.test/p/1", mapeo.UrlOrigen);
        Assert.Equal("abc123", mapeo.Huella);
        Assert.False(mapeo.Obsoleta);

        mapeo.MarcarObsoleta(fecha.AddHours(1));
        Assert.True(mapeo.Obsoleta);
        Assert.Equal(fecha.AddHours(1), mapeo.FechaConsultaUtc);

        var despues = fecha.AddHours(2);
        mapeo.MarcarObsoleta(despues);
        Assert.Equal(fecha.AddHours(1), mapeo.FechaConsultaUtc);

        mapeo.Actualizar(null, "def456", despues);
        Assert.False(mapeo.Obsoleta);
        Assert.Null(mapeo.UrlOrigen);
        Assert.Equal("def456", mapeo.Huella);

        var otraFicha = Guid.NewGuid();
        mapeo.ReasignarFicha(otraFicha);
        Assert.Equal(otraFicha, mapeo.FichaBibliotecaId);

        Assert.Throws<ArgumentException>(() => mapeo.ReasignarFicha(Guid.Empty));
        Assert.Throws<ArgumentException>(() => MapeoExterno.NormalizarUrl("ftp://origen.test/x"));
        Assert.Throws<ArgumentException>(() => MapeoExterno.NormalizarUrl("no-es-url"));
        Assert.Throws<ArgumentException>(() => MapeoExterno.NormalizarHuella(" "));
        Assert.Throws<ArgumentException>(() => new MapeoExterno(
            Guid.NewGuid(), fichaId, "f", "1", null, "", fecha));
    }

    [Fact]
    public void CorreccionLocal_marca_y_limpia_campos()
    {
        var correccion = new CorreccionLocal(Guid.NewGuid(), Guid.NewGuid());
        Assert.False(correccion.TieneAlgunCampo);
        Assert.Empty(correccion.Campos());

        correccion.Marcar(" Título ", " Colección ", " Editorial ", 3, " Rústica ", new CodigoEan(EanUno));
        Assert.True(correccion.TieneAlgunCampo);
        Assert.Equal("Título", correccion.Titulo);
        Assert.Equal("Colección", correccion.Coleccion);
        Assert.Equal("Editorial", correccion.Editorial);
        Assert.Equal(3, correccion.Numero);
        Assert.Equal("Rústica", correccion.Edicion);
        Assert.Equal(EanUno, correccion.CodigoEan?.Valor);
        Assert.Equal(
            ["titulo", "coleccion", "editorial", "numero", "edicion", "codigoEan"],
            correccion.Campos());

        correccion.LimpiarTitulo();
        correccion.LimpiarCodigo();
        Assert.False(correccion.TituloMarcado);
        Assert.False(correccion.CodigoMarcado);
        Assert.Equal(["coleccion", "editorial", "numero", "edicion"], correccion.Campos());

        correccion.LimpiarColeccion();
        correccion.LimpiarEditorial();
        correccion.LimpiarNumero();
        correccion.LimpiarEdicion();
        Assert.False(correccion.TieneAlgunCampo);
        Assert.Empty(correccion.Campos());
    }

    [Fact]
    public void EjecucionSincronizacion_completa_y_falla_con_recuentos()
    {
        var inicio = new DateTime(2026, 12, 26, 8, 0, 0, DateTimeKind.Utc);
        var ejecucion = new EjecucionSincronizacion(Guid.NewGuid(), " Mixta ", inicio);
        Assert.Equal("mixta", ejecucion.AliasFuente);
        Assert.Equal(EstadoEjecucionSincronizacion.EnCurso, ejecucion.Estado);

        ejecucion.Completar(inicio.AddSeconds(3), 10, 2, 3, 1, 4, 5);
        Assert.Equal(EstadoEjecucionSincronizacion.Correcta, ejecucion.Estado);
        Assert.Equal(10, ejecucion.Leidos);
        Assert.Equal(2, ejecucion.Nuevas);
        Assert.Equal(3, ejecucion.Actualizadas);
        Assert.Equal(1, ejecucion.ConflictosCreados);
        Assert.Equal(4, ejecucion.Obsoletos);
        Assert.Equal(5, ejecucion.Invalidos);
        Assert.Null(ejecucion.MensajeError);

        var fallida = new EjecucionSincronizacion(Guid.NewGuid(), "mixta", inicio);
        fallida.Fallar(inicio.AddSeconds(1), "Fallo de red.");
        Assert.Equal(EstadoEjecucionSincronizacion.ConError, fallida.Estado);
        Assert.Equal("Fallo de red.", fallida.MensajeError);

        Assert.Throws<ArgumentException>(() => new EjecucionSincronizacion(Guid.Empty, "a", inicio));
        Assert.Throws<ArgumentException>(() => new EjecucionSincronizacion(Guid.NewGuid(), " ", inicio));
    }

    [Fact]
    public void ConflictoSincronizacion_conserva_propuesta_candidatos_y_resolucion()
    {
        var fichaId = Guid.NewGuid();
        var candidatoUno = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var candidatoDos = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var fecha = new DateTime(2026, 12, 26, 11, 0, 0, DateTimeKind.Utc);
        var conflicto = new ConflictoSincronizacion(
            Guid.NewGuid(),
            " Fuente-Uno ",
            " ext-1 ",
            "https://origen.example.test/p/1",
            TipoConflictoSincronizacion.PosibleDuplicado,
            fichaId,
            [candidatoUno, candidatoDos, candidatoUno],
            "Colección",
            "Título",
            "Editorial",
            2,
            "Rústica",
            new CodigoEan(EanUno),
            "huella",
            fecha);

        Assert.Equal("fuente-uno", conflicto.AliasFuente);
        Assert.Equal("ext-1", conflicto.IdentificadorExterno);
        Assert.Equal(EstadoConflictoSincronizacion.Pendiente, conflicto.Estado);
        Assert.Equal(fichaId, conflicto.FichaBibliotecaId);
        Assert.Equal([candidatoDos, candidatoUno], conflicto.Candidatos());
        Assert.Equal(EanUno, conflicto.CodigoEan?.Valor);

        conflicto.Reasignar(
            TipoConflictoSincronizacion.CambioPropuesto,
            null,
            [],
            null,
            "Colección 2",
            "Título 2",
            "Editorial 2",
            null,
            null,
            null,
            "huella2",
            fecha.AddMinutes(1));
        Assert.Equal(TipoConflictoSincronizacion.CambioPropuesto, conflicto.Tipo);
        Assert.Null(conflicto.FichaBibliotecaId);
        Assert.Empty(conflicto.Candidatos());
        Assert.Null(conflicto.CodigoEan);
        Assert.Equal("huella2", conflicto.Huella);

        conflicto.MarcarAplicado(fecha.AddMinutes(2), "aplicar");
        Assert.Equal(EstadoConflictoSincronizacion.Aplicado, conflicto.Estado);
        Assert.Equal("aplicar", conflicto.AccionResolucion);
        Assert.Equal(fecha.AddMinutes(2), conflicto.FechaResolucionUtc);

        conflicto.MarcarDescartado(fecha.AddMinutes(3), "descartar");
        Assert.Equal(EstadoConflictoSincronizacion.Descartado, conflicto.Estado);

        Assert.Throws<ArgumentException>(() => new ConflictoSincronizacion(
            Guid.Empty, "f", "id", null, TipoConflictoSincronizacion.CambioPropuesto,
            null, [], "C", "T", "E", null, null, null, "h", fecha));
        Assert.Throws<ArgumentException>(() => new ConflictoSincronizacion(
            Guid.NewGuid(), "f", "id", null, TipoConflictoSincronizacion.CambioPropuesto,
            null, [], "C", " ", "E", null, null, null, "h", fecha));
    }

    [Fact]
    public void ProcedenciaTextos_traduce_enums_acciones_y_estados()
    {
        Assert.Equal(FormatoFuenteExterna.ApiJson, ProcedenciaTextos.ParsearFormato(" API-JSON "));
        Assert.Equal(FormatoFuenteExterna.FeedJson, ProcedenciaTextos.ParsearFormato("feed-json"));
        Assert.Equal(FormatoFuenteExterna.SitemapProducto, ProcedenciaTextos.ParsearFormato("sitemap-producto"));
        Assert.Equal(FormatoFuenteExterna.CalendarioHtml, ProcedenciaTextos.ParsearFormato("calendario-html"));
        Assert.Null(ProcedenciaTextos.ParsearFormato("otro"));

        foreach (var formato in Enum.GetValues<FormatoFuenteExterna>())
        {
            var texto = ProcedenciaTextos.De(formato);
            Assert.Equal(formato, ProcedenciaTextos.ParsearFormato(texto));
        }

        Assert.Equal("desconocida", ProcedenciaTextos.De(EstadoFuenteExterna.Desconocida));
        Assert.Equal("correcta", ProcedenciaTextos.De(EstadoFuenteExterna.Correcta));
        Assert.Equal("conError", ProcedenciaTextos.De(EstadoFuenteExterna.ConError));
        Assert.Equal("enCurso", ProcedenciaTextos.De(EstadoEjecucionSincronizacion.EnCurso));
        Assert.Equal("correcta", ProcedenciaTextos.De(EstadoEjecucionSincronizacion.Correcta));
        Assert.Equal("conError", ProcedenciaTextos.De(EstadoEjecucionSincronizacion.ConError));
        Assert.Equal("cambioPropuesto", ProcedenciaTextos.De(TipoConflictoSincronizacion.CambioPropuesto));
        Assert.Equal("posibleDuplicado", ProcedenciaTextos.De(TipoConflictoSincronizacion.PosibleDuplicado));
        Assert.Equal("overrideLocal", ProcedenciaTextos.De(TipoConflictoSincronizacion.OverrideLocal));
        Assert.Equal("pendiente", ProcedenciaTextos.De(EstadoConflictoSincronizacion.Pendiente));
        Assert.Equal("aplicado", ProcedenciaTextos.De(EstadoConflictoSincronizacion.Aplicado));
        Assert.Equal("descartado", ProcedenciaTextos.De(EstadoConflictoSincronizacion.Descartado));

        foreach (var accion in Enum.GetValues<AccionConflicto>())
        {
            var texto = ProcedenciaTextos.De(accion);
            Assert.Equal(accion, ProcedenciaTextos.ParsearAccion($" {texto.ToUpperInvariant()} "));
        }

        Assert.Null(ProcedenciaTextos.ParsearAccion("borrar"));
        Assert.Null(ProcedenciaTextos.ParsearAccion(null));
        Assert.Equal(EstadoConflictoSincronizacion.Pendiente, ProcedenciaTextos.ParsearEstadoConflicto(null));
        Assert.Equal(EstadoConflictoSincronizacion.Pendiente, ProcedenciaTextos.ParsearEstadoConflicto(""));
        Assert.Equal(EstadoConflictoSincronizacion.Pendiente, ProcedenciaTextos.ParsearEstadoConflicto("pendiente"));
        Assert.Equal(EstadoConflictoSincronizacion.Aplicado, ProcedenciaTextos.ParsearEstadoConflicto("aplicado"));
        Assert.Equal(EstadoConflictoSincronizacion.Descartado, ProcedenciaTextos.ParsearEstadoConflicto("descartado"));
        Assert.Null(ProcedenciaTextos.ParsearEstadoConflicto("otro"));
    }

    [Fact]
    public void HuellaFuente_es_estable_y_sensible_a_los_campos()
    {
        var uno = HuellaFuente.Calcular("Colección", "Obra", "Editorial", 1, "Rústica", EanUno);
        var igual = HuellaFuente.Calcular(" colección ", "OBRA", " editorial ", 1, "rústica", EanUno);
        var distinta = HuellaFuente.Calcular("Colección", "Obra", "Editorial", 2, "Rústica", EanUno);

        Assert.Equal(64, uno.Length);
        Assert.Equal(uno, igual);
        Assert.NotEqual(uno, distinta);
    }

    [Fact]
    public void ConfiguracionFuentes_normaliza_alias_y_devuelve_campos_con_defecto()
    {
        var configuracion = new ConfiguracionFuentes(
        [
            new FuenteExternaConfig(
                " Fuente-Uno ",
                "api-json",
                FormatoFuenteExterna.ApiJson,
                "https://origen.example.test/api",
                Campos: new Dictionary<string, string> { ["Titulo"] = " nombre " }),
        ]);

        var fuente = configuracion.Obtener("fuente-dos");
        Assert.Null(fuente);
        var encontrada = configuracion.Obtener(" FUENTE-UNO ");
        Assert.NotNull(encontrada);
        Assert.Equal("fuente-uno", encontrada.Alias);
        Assert.Equal("nombre", encontrada.Campo("titulo", "titulo"));
        Assert.Equal("porDefecto", encontrada.Campo("otro", "porDefecto"));
        Assert.Equal("fuente-uno", Assert.Single(configuracion.Listar()).Alias);
        Assert.Equal(string.Empty, ConfiguracionFuentes.NormalizarAlias(" "));
        Assert.Throws<ArgumentException>(() => new ConfiguracionFuentes(
        [
            new FuenteExternaConfig(" ", "api-json", FormatoFuenteExterna.ApiJson, "https://origen.example.test"),
        ]));
    }

    [Fact]
    public void ConfiguracionFuentesApi_lee_alias_formato_url_y_campos()
    {
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FuentesExternas:Fuentes:0:Alias"] = "Fuente-Uno",
                ["FuentesExternas:Fuentes:0:Formato"] = "api-json",
                ["FuentesExternas:Fuentes:0:Url"] = "https://origen.example.test/api",
                ["FuentesExternas:Fuentes:0:Activa"] = "false",
                ["FuentesExternas:Fuentes:0:RitmoMs"] = "500",
                ["FuentesExternas:Fuentes:0:MaximoBytes"] = "100000",
                ["FuentesExternas:Fuentes:0:RutaElementos"] = "datos.items",
                ["FuentesExternas:Fuentes:0:Campos:titulo"] = "nombre",
                ["FuentesExternas:Fuentes:1:Alias"] = "Fuente-Dos",
                ["FuentesExternas:Fuentes:1:Formato"] = "desconocido",
                ["FuentesExternas:Fuentes:1:Url"] = "https://origen.example.test/feed",
                ["FuentesExternas:Fuentes:1:Token"] = "token-de-prueba",
            })
            .Build();

        var cargadas = ConfiguracionFuentesApi.Cargar(configuracion);
        var primera = cargadas.Obtener("fuente-uno");
        Assert.NotNull(primera);
        Assert.Equal(FormatoFuenteExterna.ApiJson, primera.Formato);
        Assert.False(primera.Activa);
        Assert.Equal(500, primera.RitmoMs);
        Assert.Equal(100_000, primera.MaximoBytes);
        Assert.Equal("datos.items", primera.RutaElementos);
        Assert.Equal("nombre", primera.Campo("titulo", "titulo"));
        Assert.Null(primera.Token);

        var segunda = cargadas.Obtener("fuente-dos");
        Assert.NotNull(segunda);
        Assert.Null(segunda.Formato);
        Assert.True(segunda.Activa);
        Assert.Equal("token-de-prueba", segunda.Token);
        Assert.False(segunda.TieneFormatoValido);

        var invalida = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["FuentesExternas:Fuentes:0:Formato"] = "api-json",
                ["FuentesExternas:Fuentes:0:Url"] = "https://origen.example.test/api",
            })
            .Build();
        Assert.Throws<InvalidOperationException>(() => ConfiguracionFuentesApi.Cargar(invalida));
    }
}
