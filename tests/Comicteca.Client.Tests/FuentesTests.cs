namespace Comicteca.Client.Tests;

public sealed class FuentesTests
{
    private static readonly DateTime Fecha = new(2026, 12, 26, 10, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void Las_rutas_de_fuentes_escapan_parametros_y_son_estables()
    {
        var id = Guid.NewGuid();
        Assert.Equal("api/fuentes", ApiRutas.Fuentes);
        Assert.Equal("api/fuentes/sincronizar", ApiRutas.FuentesSincronizar);
        Assert.Equal($"api/biblioteca/fichas/{id}/procedencia", ApiRutas.BibliotecaProcedencia(id));
        Assert.Equal($"api/fuentes/conflictos/{id}/resolver", ApiRutas.FuentesResolverConflicto(id));
        Assert.Equal($"api/fuentes/mapeos/{id}", ApiRutas.FuentesMapeo(id));

        Assert.Equal("api/fuentes/ejecuciones", ApiRutas.FuentesEjecuciones());
        Assert.Equal("api/fuentes/ejecuciones", ApiRutas.FuentesEjecuciones("  ", null));
        Assert.Equal(
            "api/fuentes/ejecuciones?alias=fuente%20uno&limite=5",
            ApiRutas.FuentesEjecuciones(" fuente uno ", 5));
        Assert.Equal(
            "api/fuentes/ejecuciones?limite=10",
            ApiRutas.FuentesEjecuciones(null, 10));

        Assert.Equal("api/fuentes/conflictos", ApiRutas.FuentesConflictos());
        Assert.Equal("api/fuentes/conflictos", ApiRutas.FuentesConflictos(" "));
        Assert.Equal(
            "api/fuentes/conflictos?estado=pendiente",
            ApiRutas.FuentesConflictos(" pendiente "));
    }

    [Fact]
    public void Los_textos_de_sincronizacion_y_estados_son_compartidos()
    {
        Assert.Equal("Fuentes y sincronización", Fuentes.Titulo);
        Assert.Equal(
            "Las fuentes externas son conectores con catálogos editoriales que se configuran fuera de la aplicación para traer datos al Catálogo local. No recuperan la colección personal.",
            Fuentes.Explicacion);
        Assert.Equal("No hay fuentes externas configuradas.", Fuentes.SinFuentes);
        Assert.Equal(
            "El Catálogo se mantiene a mano o con la importación CSV. Configura una fuente solo si quieres sincronizar novedades editoriales.",
            Fuentes.SinFuentesAyuda);
        Assert.Equal("Cargando fuentes…", Fuentes.Cargando);
        Assert.Equal("Reintentar fuentes", Fuentes.Reintentar);
        Assert.Equal("Cargando procedencia…", Fuentes.CargandoProcedencia);
        Assert.Equal(Fuentes.SinFuentesActivas, Fuentes.SincronizacionCompletada(0));
        Assert.Equal("Sincronización completada: 1 ejecución.", Fuentes.SincronizacionCompletada(1));
        Assert.Equal("Sincronización completada: 3 ejecuciones.", Fuentes.SincronizacionCompletada(3));

        Assert.Equal("Última sincronización correcta", Fuentes.EstadoFuente("correcta"));
        Assert.Equal("Última sincronización con error", Fuentes.EstadoFuente("ConError"));
        Assert.Equal("Sin sincronizar", Fuentes.EstadoFuente(null));
        Assert.Equal("Sin sincronizar", Fuentes.EstadoFuente("desconocida"));

        Assert.Equal("Correcta", Fuentes.EstadoEjecucion("correcta"));
        Assert.Equal("Con error", Fuentes.EstadoEjecucion("conError"));
        Assert.Equal("En curso", Fuentes.EstadoEjecucion("enCurso"));
        Assert.Equal("Otro", Fuentes.EstadoEjecucion("Otro"));
        Assert.Equal("Desconocido", Fuentes.EstadoEjecucion(null));

        Assert.Equal("Cambio propuesto", Fuentes.TipoConflicto("cambioPropuesto"));
        Assert.Equal("Posible duplicado", Fuentes.TipoConflicto("posibleDuplicado"));
        Assert.Equal("Corrección local", Fuentes.TipoConflicto("overrideLocal"));
        Assert.Equal("otro", Fuentes.TipoConflicto("otro"));
        Assert.Equal("Conflicto", Fuentes.TipoConflicto(null));

        Assert.Equal("Aplicado", Fuentes.EstadoConflicto("aplicado"));
        Assert.Equal("Descartado", Fuentes.EstadoConflicto("descartado"));
        Assert.Equal("Pendiente", Fuentes.EstadoConflicto("pendiente"));
        Assert.Equal("Pendiente", Fuentes.EstadoConflicto(null));

        Assert.Equal("API JSON", Fuentes.FormatoFuente("api-json"));
        Assert.Equal("Feed JSON", Fuentes.FormatoFuente("feed-json"));
        Assert.Equal("Sitemap de producto", Fuentes.FormatoFuente("sitemap-producto"));
        Assert.Equal("Calendario HTML", Fuentes.FormatoFuente("calendario-html"));
        Assert.Equal("otro", Fuentes.FormatoFuente("otro"));
        Assert.Equal("Desconocido", Fuentes.FormatoFuente(null));
    }

    [Fact]
    public void El_estado_visible_y_los_resumenes_muestran_los_datos_de_fuentes()
    {
        var activa = new FuenteExternaDto(
            "fuente-uno",
            "api-json",
            true,
            true,
            "correcta",
            Fecha,
            Fecha,
            null);
        var inactiva = activa with { Activa = false };
        var sinSincronizar = activa with { UltimoEstado = "desconocida", UltimaSincronizacionUtc = null };

        Assert.Equal(
            "Última sincronización correcta · 2026-12-26 10:30 UTC",
            Fuentes.EstadoVisible(activa));
        Assert.Equal(Fuentes.Inactiva, Fuentes.EstadoVisible(inactiva));
        Assert.Equal("Sin sincronizar", Fuentes.EstadoVisible(sinSincronizar));
        Assert.Throws<ArgumentNullException>(() => Fuentes.EstadoVisible(null!));

        var ejecucion = new EjecucionSincronizacionDto(
            Guid.NewGuid(),
            "fuente-uno",
            Fecha,
            Fecha.AddMinutes(1),
            "correcta",
            10,
            2,
            3,
            4,
            1,
            5,
            null);
        Assert.Equal(
            "Leídos 10 · Nuevas 2 · Actualizadas 3 · Conflictos 4 · Obsoletos 1 · Inválidos 5",
            Fuentes.ResumenEjecucion(ejecucion));
        Assert.Throws<ArgumentNullException>(() => Fuentes.ResumenEjecucion(null!));

        var conflicto = new ConflictoSincronizacionDto(
            Guid.NewGuid(),
            "fuente-uno",
            "ext-1",
            null,
            "cambioPropuesto",
            "pendiente",
            null,
            [],
            "Coleccion Uno",
            "Obra Uno",
            "Editorial Uno",
            1,
            "Cartone",
            "9780306406157",
            Fecha,
            null,
            null);
        Assert.Equal(
            "Obra Uno · Editorial Uno · Coleccion Uno · Tomo 1 · Cartone · EAN/ISBN: 9780306406157",
            Fuentes.DetalleConflicto(conflicto));
        Assert.Equal(
            "Obra Uno · Editorial Uno · Coleccion Uno · Tomo único",
            Fuentes.DetalleConflicto(conflicto with { Numero = null, Edicion = " ", CodigoEan = null }));
        Assert.Throws<ArgumentNullException>(() => Fuentes.DetalleConflicto(null!));

        var mapeo = new MapeoExternoDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "fuente-uno",
            "ext-1",
            "https://origen.example.test/producto/ext-1",
            Fecha,
            "abc123",
            false);
        Assert.Equal(
            "fuente-uno · ext-1 · https://origen.example.test/producto/ext-1",
            Fuentes.DetalleMapeo(mapeo));
        Assert.Equal(
            "fuente-uno · ext-1 · sin URL",
            Fuentes.DetalleMapeo(mapeo with { UrlOrigen = null }));
        Assert.Equal(
            "fuente-uno · ext-1 · sin URL · Obsoleta",
            Fuentes.DetalleMapeo(mapeo with { UrlOrigen = " ", Obsoleta = true }));
        Assert.Throws<ArgumentNullException>(() => Fuentes.DetalleMapeo(null!));

        Assert.Equal(string.Empty, Fuentes.Fecha(null));
        Assert.Equal("2026-12-26 10:30 UTC", Fuentes.Fecha(Fecha));
    }
}
