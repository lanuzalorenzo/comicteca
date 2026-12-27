using System.Text.Json;
using Aplicacion = Comicteca.Application;
using Cliente = Comicteca.Client;

namespace Comicteca.Tests;

public sealed class ContratoDeFuentesTests
{
    private static readonly JsonSerializerOptions OpcionesWeb = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Las_fuentes_y_ejecuciones_del_servidor_se_leen_con_el_contrato_del_cliente()
    {
        var fecha = new DateTime(2026, 12, 26, 10, 30, 0, DateTimeKind.Utc);
        Aplicacion.FuenteExternaDto[] fuentes =
        [
            new("fuente-uno", "api-json", true, true, "correcta", fecha, fecha, null),
        ];
        var fuentesLeidas = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(fuentes, OpcionesWeb),
            Cliente.Formato.FuentesAdministracion);
        Assert.NotNull(fuentesLeidas);
        var fuente = Assert.Single(fuentesLeidas);
        Assert.Equal("fuente-uno", fuente.Alias);
        Assert.Equal("api-json", fuente.Formato);
        Assert.True(fuente.Activa);
        Assert.True(fuente.Configurada);
        Assert.Equal("correcta", fuente.UltimoEstado);
        Assert.Equal(fecha, fuente.UltimaSincronizacionUtc);
        Assert.Equal(fecha, fuente.UltimaSincronizacionCorrectaUtc);
        Assert.Null(fuente.UltimoError);

        var ejecucionId = Guid.NewGuid();
        Aplicacion.EjecucionSincronizacionDto[] ejecuciones =
        [
            new(
                ejecucionId,
                "fuente-uno",
                fecha,
                fecha.AddSeconds(2),
                "correcta",
                3,
                1,
                2,
                0,
                0,
                1,
                null),
        ];
        var ejecucionesLeidas = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(ejecuciones, OpcionesWeb),
            Cliente.Formato.EjecucionesSincronizacion);
        Assert.NotNull(ejecucionesLeidas);
        var ejecucion = Assert.Single(ejecucionesLeidas);
        Assert.Equal(ejecucionId, ejecucion.Id);
        Assert.Equal("fuente-uno", ejecucion.AliasFuente);
        Assert.Equal(fecha, ejecucion.FechaInicioUtc);
        Assert.Equal(fecha.AddSeconds(2), ejecucion.FechaFinUtc);
        Assert.Equal("correcta", ejecucion.Estado);
        Assert.Equal(3, ejecucion.Leidos);
        Assert.Equal(1, ejecucion.Nuevas);
        Assert.Equal(2, ejecucion.Actualizadas);
        Assert.Equal(0, ejecucion.ConflictosCreados);
        Assert.Equal(0, ejecucion.Obsoletos);
        Assert.Equal(1, ejecucion.Invalidos);
        Assert.Null(ejecucion.MensajeError);

        var resultado = new Comicteca.Api.ResultadoSincronizacionFuentes(ejecuciones);
        var resultadoLeido = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(resultado, OpcionesWeb),
            Cliente.Formato.ResultadoSincronizacion);
        Assert.NotNull(resultadoLeido);
        Assert.Equal(ejecucionId, Assert.Single(resultadoLeido.Ejecuciones).Id);
    }

    [Fact]
    public void Los_conflictos_y_la_procedencia_del_servidor_se_leen_con_el_contrato_del_cliente()
    {
        var fecha = new DateTime(2026, 12, 26, 11, 0, 0, DateTimeKind.Utc);
        var conflictoId = Guid.NewGuid();
        var fichaId = Guid.NewGuid();
        var candidatoId = Guid.NewGuid();
        Aplicacion.ConflictoSincronizacionDto[] conflictos =
        [
            new(
                conflictoId,
                "fuente-uno",
                "ext-1",
                "https://origen.example.test/producto/ext-1",
                "cambioPropuesto",
                "pendiente",
                fichaId,
                [candidatoId],
                "Coleccion Uno",
                "Obra Uno",
                "Editorial Uno",
                1,
                "Cartone",
                "9780306406157",
                fecha,
                null,
                null),
        ];
        var conflictosLeidos = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(conflictos, OpcionesWeb),
            Cliente.Formato.ConflictosSincronizacion);
        Assert.NotNull(conflictosLeidos);
        var conflicto = Assert.Single(conflictosLeidos);
        Assert.Equal(conflictoId, conflicto.Id);
        Assert.Equal("fuente-uno", conflicto.AliasFuente);
        Assert.Equal("ext-1", conflicto.IdentificadorExterno);
        Assert.Equal("https://origen.example.test/producto/ext-1", conflicto.UrlOrigen);
        Assert.Equal("cambioPropuesto", conflicto.Tipo);
        Assert.Equal("pendiente", conflicto.Estado);
        Assert.Equal(fichaId, conflicto.FichaBibliotecaId);
        Assert.Equal([candidatoId], conflicto.CandidatosIds);
        Assert.Equal("Coleccion Uno", conflicto.Coleccion);
        Assert.Equal("Obra Uno", conflicto.Titulo);
        Assert.Equal("Editorial Uno", conflicto.Editorial);
        Assert.Equal(1, conflicto.Numero);
        Assert.Equal("Cartone", conflicto.Edicion);
        Assert.Equal("9780306406157", conflicto.CodigoEan);
        Assert.Equal(fecha, conflicto.FechaDeteccionUtc);
        Assert.Null(conflicto.FechaResolucionUtc);
        Assert.Null(conflicto.AccionResolucion);

        var mapeoId = Guid.NewGuid();
        var servidor = new Aplicacion.ProcedenciaFichaDto(
            fichaId,
            true,
            [
                new Aplicacion.MapeoExternoDto(
                    mapeoId,
                    fichaId,
                    "fuente-uno",
                    "ext-1",
                    "https://origen.example.test/producto/ext-1",
                    fecha,
                    "abc123",
                    false),
            ],
            ["Titulo", "Edicion"]);
        var procedencia = JsonSerializer.Deserialize(
            JsonSerializer.Serialize(servidor, OpcionesWeb),
            Cliente.Formato.ProcedenciaFicha);
        Assert.NotNull(procedencia);
        Assert.Equal(fichaId, procedencia.FichaBibliotecaId);
        Assert.True(procedencia.TieneCodigoEan);
        Assert.Equal(["Titulo", "Edicion"], procedencia.CamposCorregidos);
        var mapeo = Assert.Single(procedencia.Mapeos);
        Assert.Equal(mapeoId, mapeo.Id);
        Assert.Equal(fichaId, mapeo.FichaBibliotecaId);
        Assert.Equal("fuente-uno", mapeo.AliasFuente);
        Assert.Equal("ext-1", mapeo.IdentificadorExterno);
        Assert.Equal("https://origen.example.test/producto/ext-1", mapeo.UrlOrigen);
        Assert.Equal(fecha, mapeo.FechaConsultaUtc);
        Assert.Equal("abc123", mapeo.Huella);
        Assert.False(mapeo.Obsoleta);
    }

    [Fact]
    public void Las_peticiones_de_fuentes_y_resolucion_usan_camel_case()
    {
        var sincronizar = new Cliente.PeticionSincronizarFuente("fuente-uno");
        var jsonSincronizar = JsonSerializer.Serialize(sincronizar, Cliente.Formato.PeticionSincronizar);
        Assert.Equal("{\"alias\":\"fuente-uno\"}", jsonSincronizar);
        Assert.Equal(
            sincronizar,
            JsonSerializer.Deserialize(jsonSincronizar, Cliente.Formato.PeticionSincronizar));

        var fichaId = Guid.NewGuid();
        var resolver = new Cliente.PeticionResolverConflicto("vincular", fichaId);
        var jsonResolver = JsonSerializer.Serialize(resolver, Cliente.Formato.PeticionResolverConflicto);
        Assert.Equal(
            $"{{\"accion\":\"vincular\",\"fichaId\":\"{fichaId}\"}}",
            jsonResolver);
        Assert.Equal(
            resolver,
            JsonSerializer.Deserialize(jsonResolver, Cliente.Formato.PeticionResolverConflicto));

        var sinFicha = new Cliente.PeticionResolverConflicto("descartar", null);
        Assert.Equal(
            "{\"accion\":\"descartar\"}",
            JsonSerializer.Serialize(sinFicha, Cliente.Formato.PeticionResolverConflicto));
    }
}
