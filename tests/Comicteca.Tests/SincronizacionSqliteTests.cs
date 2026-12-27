using Comicteca.Api;
using Comicteca.Application;
using Comicteca.Domain;
using Comicteca.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

/// <summary>
/// Sincronización transaccional de fuentes externas contra el Catálogo local
/// sobre SQLite temporal, con adaptadores y descargadores falsos: sin red,
/// sin fuentes reales y con datos sintéticos.
/// </summary>
public sealed class SincronizacionSqliteTests : IDisposable
{
    private const string EanUno = "9780306406157";
    private const string EanDos = "4006381333931";

    private readonly string _ruta = Path.Combine(
        Path.GetTempPath(),
        $"comicteca-sync-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_ruta))
        {
            File.Delete(_ruta);
        }
    }

    [Fact]
    public async Task Sincroniza_altas_con_mapeo_y_es_idempotente()
    {
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", codigo: EanUno));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            Assert.Equal(EstadoSolicitudSincronizacion.Ejecutada, resultado.Estado);
            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal("fuente-uno", ejecucion.AliasFuente);
            Assert.Equal("correcta", ejecucion.Estado);
            Assert.Equal(1, ejecucion.Leidos);
            Assert.Equal(1, ejecucion.Nuevas);
            Assert.Equal(0, ejecucion.Actualizadas);
            Assert.Equal(0, ejecucion.ConflictosCreados);
            Assert.Equal(0, ejecucion.Obsoletos);
            Assert.Equal(0, ejecucion.Invalidos);
        }

        await using (var db = CrearContextoAsync())
        {
            Assert.Equal(1, await db.FichasBiblioteca.CountAsync());
            Assert.Equal(1, await db.ColeccionesBiblioteca.CountAsync());
            Assert.Equal(1, await db.ObrasBiblioteca.CountAsync());
            var mapeo = await db.MapeosExternos.AsNoTracking().SingleAsync();
            Assert.Equal("fuente-uno", mapeo.AliasFuente);
            Assert.Equal("ext-1", mapeo.IdentificadorExterno);
            Assert.Equal("https://origen.example.test/producto/ext-1", mapeo.UrlOrigen);
            Assert.False(mapeo.Obsoleta);
            var fuente = await db.FuentesCatalogo.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoFuenteExterna.Correcta, fuente.UltimoEstado);
            Assert.Null(fuente.UltimoError);
            Assert.NotNull(fuente.UltimaSincronizacionUtc);
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", codigo: EanUno));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal("correcta", ejecucion.Estado);
            Assert.Equal(0, ejecucion.Nuevas);
            Assert.Equal(0, ejecucion.Actualizadas);
            Assert.Equal(0, ejecucion.ConflictosCreados);
            Assert.Equal(0, ejecucion.Obsoletos);
        }

        await using (var db = CrearContextoAsync())
        {
            Assert.Equal(1, await db.FichasBiblioteca.CountAsync());
            Assert.Equal(1, await db.MapeosExternos.CountAsync());
            Assert.Equal(2, await db.EjecucionesSincronizacion.CountAsync());
        }
    }

    [Fact]
    public async Task Los_cambios_bibliograficos_actualizan_la_ficha_y_cuentan_actualizadas()
    {
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));
            await SincronizarAsync(db, Configuracion(), adaptador);
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta(
                "ext-1",
                titulo: "Obra Renombrada",
                coleccion: "Colección Nueva"));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.Nuevas);
            Assert.Equal(1, ejecucion.Actualizadas);
            Assert.Equal(0, ejecucion.ConflictosCreados);
        }

        await using (var db = CrearContextoAsync())
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync();
            var obra = await db.ObrasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == ficha.ObraId);
            var coleccion = await db.ColeccionesBiblioteca.AsNoTracking()
                .SingleAsync(otra => otra.Id == obra.ColeccionId);
            Assert.Equal("Obra Renombrada", obra.Titulo);
            Assert.Equal("Colección Nueva", coleccion.Nombre);
            Assert.Equal(1, await db.ObrasBiblioteca.CountAsync());
            Assert.Equal(1, await db.ColeccionesBiblioteca.CountAsync());
        }
    }

    [Fact]
    public async Task Un_cambio_de_edicion_queda_en_conflicto_sin_sobrescribir_la_ficha()
    {
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));
            await SincronizarAsync(db, Configuracion(), adaptador);
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", edicion: "Cartoné"));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.Actualizadas);
            Assert.Equal(1, ejecucion.ConflictosCreados);
        }

        await using (var db = CrearContextoAsync())
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync();
            Assert.Equal("Rustica", ficha.Edicion);
            var conflicto = await db.ConflictosSincronizacion.AsNoTracking().SingleAsync();
            Assert.Equal(TipoConflictoSincronizacion.CambioPropuesto, conflicto.Tipo);
            Assert.Equal(EstadoConflictoSincronizacion.Pendiente, conflicto.Estado);
            Assert.Equal(ficha.Id, conflicto.FichaBibliotecaId);
            Assert.Equal("Cartoné", conflicto.Edicion);
            Assert.Equal("ext-1", conflicto.IdentificadorExterno);
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", edicion: "Cartoné"));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.ConflictosCreados);
        }

        await using (var db = CrearContextoAsync())
        {
            var conflicto = await db.ConflictosSincronizacion.AsNoTracking().SingleAsync();
            Assert.Equal("Cartoné", conflicto.Edicion);
        }
    }

    [Fact]
    public async Task La_correccion_local_bloquea_la_sobrescritura_con_override_local()
    {
        Guid fichaId;
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));
            await SincronizarAsync(db, Configuracion(), adaptador);
            fichaId = await db.FichasBiblioteca.AsNoTracking().Select(ficha => ficha.Id).SingleAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var correccion = new CorreccionLocal(Guid.NewGuid(), fichaId);
            correccion.Marcar(
                titulo: "Obra Local",
                coleccion: "Coleccion Uno",
                editorial: "Editorial Uno",
                numero: 1,
                edicion: "Rustica",
                codigoEan: null);
            db.CorreccionesLocales.Add(correccion);
            await db.SaveChangesAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", titulo: "Obra Externa"));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.Actualizadas);
            Assert.Equal(1, ejecucion.ConflictosCreados);
        }

        await using (var db = CrearContextoAsync())
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync();
            var obra = await db.ObrasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == ficha.ObraId);
            Assert.Equal("Obra Uno", obra.Titulo);
            var conflicto = await db.ConflictosSincronizacion.AsNoTracking().SingleAsync();
            Assert.Equal(TipoConflictoSincronizacion.OverrideLocal, conflicto.Tipo);
            Assert.Equal(fichaId, conflicto.FichaBibliotecaId);
            Assert.Equal("Obra Externa", conflicto.Titulo);
            var correccion = await db.CorreccionesLocales.AsNoTracking().SingleAsync();
            Assert.True(correccion.TituloMarcado);
        }
    }

    [Fact]
    public async Task Empareja_por_ean_y_por_clave_natural_sin_crear_fichas()
    {
        Guid fichaEanId;
        Guid fichaNaturalId;
        await using (var db = await CrearMigradoAsync())
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Empareja");
            var obraEan = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Ean");
            var obraNatural = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Natural");
            var fichaEan = new FichaBiblioteca(
                Guid.NewGuid(),
                obraEan.Id,
                "Editorial A",
                1,
                "Rustica",
                new CodigoEan(EanUno));
            var fichaNatural = new FichaBiblioteca(
                Guid.NewGuid(),
                obraNatural.Id,
                "Editorial B",
                2,
                "Cartone");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.AddRange(obraEan, obraNatural);
            db.FichasBiblioteca.AddRange(fichaEan, fichaNatural);
            await db.SaveChangesAsync();
            fichaEanId = fichaEan.Id;
            fichaNaturalId = fichaNatural.Id;
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(new PropuestaFuente(
                "por-ean",
                "https://origen.example.test/producto/por-ean",
                "Colección Empareja",
                "Obra Ean",
                "Editorial A",
                "1",
                "Rustica",
                "978-0-306-40615-7"));
            adaptador.Propuestas.Add(new PropuestaFuente(
                "por-clave",
                "https://origen.example.test/producto/por-clave",
                "Colección Empareja",
                "Obra Natural",
                "Editorial B",
                "2",
                "Cartone",
                null));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.Nuevas);
            Assert.Equal(0, ejecucion.Actualizadas);
            Assert.Equal(0, ejecucion.ConflictosCreados);
            Assert.Equal(0, ejecucion.Obsoletos);
        }

        await using (var db = CrearContextoAsync())
        {
            Assert.Equal(2, await db.FichasBiblioteca.CountAsync());
            var mapeos = await db.MapeosExternos.AsNoTracking().ToListAsync();
            Assert.Equal(2, mapeos.Count);
            Assert.Equal(
                fichaEanId,
                Assert.Single(mapeos, mapeo => mapeo.IdentificadorExterno == "por-ean").FichaBibliotecaId);
            Assert.Equal(
                fichaNaturalId,
                Assert.Single(mapeos, mapeo => mapeo.IdentificadorExterno == "por-clave").FichaBibliotecaId);
        }
    }

    [Fact]
    public async Task Un_posible_duplicado_crea_conflicto_con_todos_los_candidatos()
    {
        Guid fichaUnoId;
        Guid fichaDosId;
        await using (var db = await CrearMigradoAsync())
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Duplicada");
            var obraUno = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Duplicada");
            var obraDos = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Duplicada");
            var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obraUno.Id, "Editorial Dup", 1, "Rustica");
            var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obraDos.Id, "Editorial Dup", 1, "Rustica");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.AddRange(obraUno, obraDos);
            db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
            await db.SaveChangesAsync();
            fichaUnoId = fichaUno.Id;
            fichaDosId = fichaDos.Id;
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(new PropuestaFuente(
                "dup-1",
                "https://origen.example.test/producto/dup-1",
                "Colección Duplicada",
                "Obra Duplicada",
                "Editorial Dup",
                "1",
                "Rustica",
                null));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.Nuevas);
            Assert.Equal(1, ejecucion.ConflictosCreados);
        }

        await using (var db = CrearContextoAsync())
        {
            var conflicto = await db.ConflictosSincronizacion.AsNoTracking().SingleAsync();
            Assert.Equal(TipoConflictoSincronizacion.PosibleDuplicado, conflicto.Tipo);
            Assert.Null(conflicto.FichaBibliotecaId);
            Assert.Equal(
                new[] { fichaUnoId, fichaDosId }.OrderBy(id => id).ToArray(),
                conflicto.Candidatos().OrderBy(id => id).ToArray());
        }
    }

    [Fact]
    public async Task Un_posible_duplicado_se_cierra_si_la_siguiente_sincronizacion_encuentra_un_solo_candidato()
    {
        Guid fichaUnoId;
        Guid fichaDosId;
        await using (var db = await CrearMigradoAsync())
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Cierre");
            var obraUno = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Cierre");
            var obraDos = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Cierre");
            var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obraUno.Id, "Editorial Cierre", 1, "Rustica");
            var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obraDos.Id, "Editorial Cierre", 1, "Rustica");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.AddRange(obraUno, obraDos);
            db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
            await db.SaveChangesAsync();
            fichaUnoId = fichaUno.Id;
            fichaDosId = fichaDos.Id;
        }

        var propuesta = new PropuestaFuente(
            "dup-cierre",
            "https://origen.example.test/producto/dup-cierre",
            "Colección Cierre",
            "Obra Cierre",
            "Editorial Cierre",
            "1",
            "Rustica",
            null);

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(propuesta);
            await SincronizarAsync(db, Configuracion(), adaptador);
        }

        await using (var db = CrearContextoAsync())
        {
            var conflicto = await db.ConflictosSincronizacion.AsNoTracking().SingleAsync();
            Assert.Equal(TipoConflictoSincronizacion.PosibleDuplicado, conflicto.Tipo);
            Assert.Equal(EstadoConflictoSincronizacion.Pendiente, conflicto.Estado);

            var sobrante = await db.FichasBiblioteca.SingleAsync(ficha => ficha.Id == fichaDosId);
            db.FichasBiblioteca.Remove(sobrante);
            await db.SaveChangesAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(propuesta);

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.ConflictosCreados);
        }

        await using (var db = CrearContextoAsync())
        {
            var mapeo = await db.MapeosExternos.AsNoTracking().SingleAsync();
            Assert.Equal(fichaUnoId, mapeo.FichaBibliotecaId);
            Assert.Equal("dup-cierre", mapeo.IdentificadorExterno);
            var conflicto = await db.ConflictosSincronizacion.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoConflictoSincronizacion.Aplicado, conflicto.Estado);
            Assert.Equal(fichaUnoId, conflicto.FichaBibliotecaId);
            Assert.Equal("vincular", conflicto.AccionResolucion);
            Assert.Empty(conflicto.Candidatos());
        }
    }

    [Fact]
    public async Task Los_obsoletos_marcan_mapeos_sin_borrar_fichas_ni_asociaciones()
    {
        Guid fichaId;
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));
            await SincronizarAsync(db, Configuracion(), adaptador);
            fichaId = await db.FichasBiblioteca.AsNoTracking().Select(ficha => ficha.Id).SingleAsync();
            db.AsociacionesCuenta.Add(new AsociacionCuenta(
                Guid.NewGuid(),
                "cuenta-sincronizacion",
                fichaId,
                tengo: true,
                leido: true));
            await db.SaveChangesAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.Nuevas);
            Assert.Equal(1, ejecucion.Obsoletos);
        }

        await using (var db = CrearContextoAsync())
        {
            var mapeo = await db.MapeosExternos.AsNoTracking().SingleAsync();
            Assert.True(mapeo.Obsoleta);
            Assert.Equal(1, await db.FichasBiblioteca.CountAsync());
            var asociacion = await db.AsociacionesCuenta.AsNoTracking().SingleAsync();
            Assert.Equal(fichaId, asociacion.FichaBibliotecaId);
            Assert.True(asociacion.Tengo);
            Assert.True(asociacion.Leido);
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal(0, ejecucion.Nuevas);
            Assert.Equal(0, ejecucion.Obsoletos);
        }

        await using (var db = CrearContextoAsync())
        {
            var mapeo = await db.MapeosExternos.AsNoTracking().SingleAsync();
            Assert.False(mapeo.Obsoleta);
            Assert.Equal(1, await db.FichasBiblioteca.CountAsync());
        }
    }

    [Fact]
    public async Task Las_propuestas_invalidas_se_cuentan_sin_escribir_ficha()
    {
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(new PropuestaFuente(
                "sin-titulo",
                null,
                "Colección Inválida",
                null,
                "Editorial Uno",
                "1",
                "Rustica",
                null));
            adaptador.Propuestas.Add(Propuesta("valida", titulo: "Obra Válida"));

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal("correcta", ejecucion.Estado);
            Assert.Equal(2, ejecucion.Leidos);
            Assert.Equal(1, ejecucion.Nuevas);
            Assert.Equal(1, ejecucion.Invalidos);
        }

        await using (var db = CrearContextoAsync())
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync();
            var obra = await db.ObrasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == ficha.ObraId);
            Assert.Equal("Obra Válida", obra.Titulo);
            var mapeo = await db.MapeosExternos.AsNoTracking().SingleAsync();
            Assert.Equal("valida", mapeo.IdentificadorExterno);
        }
    }

    [Fact]
    public async Task Un_fallo_de_la_fuente_registra_ejecucion_con_error_y_conserva_la_ultima_correcta()
    {
        DateTime? ultimaCorrecta;
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));
            await SincronizarAsync(db, Configuracion(), adaptador);
            ultimaCorrecta = await db.FuentesCatalogo.AsNoTracking()
                .Select(fuente => fuente.UltimaSincronizacionCorrectaUtc)
                .SingleAsync();
            Assert.NotNull(ultimaCorrecta);
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso
            {
                Error = new InvalidOperationException("fallo controlado de la fuente"),
            };

            var resultado = await SincronizarAsync(db, Configuracion(), adaptador);

            var ejecucion = Assert.Single(resultado.Ejecuciones);
            Assert.Equal("conError", ejecucion.Estado);
            Assert.False(string.IsNullOrWhiteSpace(ejecucion.MensajeError));
        }

        await using (var db = CrearContextoAsync())
        {
            var fuente = await db.FuentesCatalogo.AsNoTracking().SingleAsync();
            Assert.Equal(1, await db.FuentesCatalogo.CountAsync());
            Assert.Equal(EstadoFuenteExterna.ConError, fuente.UltimoEstado);
            Assert.False(string.IsNullOrWhiteSpace(fuente.UltimoError));
            Assert.Equal(ultimaCorrecta, fuente.UltimaSincronizacionCorrectaUtc);
            Assert.Equal(EstadoEjecucionSincronizacion.ConError,
                (await db.EjecucionesSincronizacion.AsNoTracking()
                    .OrderByDescending(ejecucion => ejecucion.FechaInicioUtc)
                    .FirstAsync()).Estado);
            Assert.Equal(1, await db.FichasBiblioteca.CountAsync());
            Assert.Equal(1, await db.MapeosExternos.CountAsync());
        }
    }

    [Fact]
    public async Task Aplicar_un_override_local_actualiza_la_ficha_y_limpia_la_correccion()
    {
        Guid fichaId;
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", codigo: EanUno));
            await SincronizarAsync(db, Configuracion(), adaptador);
            fichaId = await db.FichasBiblioteca.AsNoTracking().Select(ficha => ficha.Id).SingleAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var correccion = new CorreccionLocal(Guid.NewGuid(), fichaId);
            correccion.Marcar(
                titulo: "Obra Local",
                coleccion: "Coleccion Uno",
                editorial: "Editorial Uno",
                numero: 1,
                edicion: "Rustica",
                codigoEan: new CodigoEan(EanUno));
            db.CorreccionesLocales.Add(correccion);
            await db.SaveChangesAsync();
        }

        Guid conflictoId;
        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", titulo: "Obra Externa", codigo: EanUno));
            await SincronizarAsync(db, Configuracion(), adaptador);
            conflictoId = await db.ConflictosSincronizacion.AsNoTracking().Select(conflicto => conflicto.Id).SingleAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var resultado = await ResolverAsync(db, conflictoId, AccionConflicto.Aplicar, fichaId);

            Assert.Equal(EstadoResolucionConflicto.Resuelto, resultado.Estado);
            Assert.NotNull(resultado.Conflicto);
            Assert.Equal("aplicado", resultado.Conflicto!.Estado);
            Assert.Equal("aplicar", resultado.Conflicto.AccionResolucion);
            Assert.NotNull(resultado.Conflicto.FechaResolucionUtc);
        }

        await using (var db = CrearContextoAsync())
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync();
            var obra = await db.ObrasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == ficha.ObraId);
            Assert.Equal("Obra Externa", obra.Titulo);
            Assert.Empty(await db.CorreccionesLocales.AsNoTracking().ToListAsync());
            var mapeo = await db.MapeosExternos.AsNoTracking().SingleAsync();
            Assert.Equal(fichaId, mapeo.FichaBibliotecaId);
            Assert.Equal("ext-1", mapeo.IdentificadorExterno);
        }
    }

    [Fact]
    public async Task Descartar_un_conflicto_no_modifica_la_ficha()
    {
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));
            await SincronizarAsync(db, Configuracion(), adaptador);
        }

        Guid conflictoId;
        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", edicion: "Cartoné"));
            await SincronizarAsync(db, Configuracion(), adaptador);
            conflictoId = await db.ConflictosSincronizacion.AsNoTracking().Select(conflicto => conflicto.Id).SingleAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var resultado = await ResolverAsync(db, conflictoId, AccionConflicto.Descartar, null);

            Assert.Equal(EstadoResolucionConflicto.Resuelto, resultado.Estado);
            Assert.Equal("descartado", resultado.Conflicto!.Estado);
            Assert.Equal("descartar", resultado.Conflicto.AccionResolucion);
        }

        await using (var db = CrearContextoAsync())
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync();
            Assert.Equal("Rustica", ficha.Edicion);
            Assert.Equal(1, await db.MapeosExternos.CountAsync());
        }
    }

    [Fact]
    public async Task Vincular_un_conflicto_por_duplicado_crea_el_mapeo_a_la_ficha_elegida()
    {
        Guid fichaUnoId;
        await using (var db = await CrearMigradoAsync())
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Vincular");
            var obraUno = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Vincular");
            var obraDos = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Vincular");
            var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obraUno.Id, "Editorial V", 1, "Rustica");
            var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obraDos.Id, "Editorial V", 1, "Rustica");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.AddRange(obraUno, obraDos);
            db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
            await db.SaveChangesAsync();
            fichaUnoId = fichaUno.Id;
        }

        Guid conflictoId;
        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(new PropuestaFuente(
                "dup-vincular",
                "https://origen.example.test/producto/dup-vincular",
                "Colección Vincular",
                "Obra Vincular",
                "Editorial V",
                "1",
                "Rustica",
                null));
            await SincronizarAsync(db, Configuracion(), adaptador);
            conflictoId = await db.ConflictosSincronizacion.AsNoTracking().Select(conflicto => conflicto.Id).SingleAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var invalido = await ResolverAsync(db, conflictoId, AccionConflicto.Vincular, null);
            Assert.Equal(EstadoResolucionConflicto.Invalido, invalido.Estado);

            var inexistente = await ResolverAsync(db, conflictoId, AccionConflicto.Vincular, Guid.NewGuid());
            Assert.Equal(EstadoResolucionConflicto.Invalido, inexistente.Estado);
        }

        await using (var db = CrearContextoAsync())
        {
            var resultado = await ResolverAsync(db, conflictoId, AccionConflicto.Vincular, fichaUnoId);

            Assert.Equal(EstadoResolucionConflicto.Resuelto, resultado.Estado);
            Assert.Equal("aplicado", resultado.Conflicto!.Estado);
            Assert.Equal("vincular", resultado.Conflicto.AccionResolucion);
        }

        await using (var db = CrearContextoAsync())
        {
            var mapeo = await db.MapeosExternos.AsNoTracking().SingleAsync();
            Assert.Equal(fichaUnoId, mapeo.FichaBibliotecaId);
            Assert.Equal("dup-vincular", mapeo.IdentificadorExterno);
            Assert.Equal(2, await db.FichasBiblioteca.CountAsync());
        }
    }

    [Fact]
    public async Task Crear_desde_un_duplicado_crea_ficha_si_ya_no_choca_y_avisa_si_choca()
    {
        Guid conflictoId = Guid.Empty;
        Guid fichaUnoId = Guid.Empty;
        Guid fichaDosId = Guid.Empty;
        await using (var db = await CrearMigradoAsync())
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Crear");
            var obraUno = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Crear");
            var obraDos = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Crear");
            var fichaUno = new FichaBiblioteca(Guid.NewGuid(), obraUno.Id, "Editorial C", 1, "Rustica");
            var fichaDos = new FichaBiblioteca(Guid.NewGuid(), obraDos.Id, "Editorial C", 1, "Rustica");
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.AddRange(obraUno, obraDos);
            db.FichasBiblioteca.AddRange(fichaUno, fichaDos);
            await db.SaveChangesAsync();
            fichaUnoId = fichaUno.Id;
            fichaDosId = fichaDos.Id;

            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(new PropuestaFuente(
                "dup-crear",
                "https://origen.example.test/producto/dup-crear",
                "Colección Crear",
                "Obra Crear",
                "Editorial C",
                "1",
                "Rustica",
                null));
            await SincronizarAsync(db, Configuracion(), adaptador);
            conflictoId = await db.ConflictosSincronizacion.AsNoTracking()
                .Select(conflicto => conflicto.Id)
                .SingleAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var choca = await ResolverAsync(db, conflictoId, AccionConflicto.Crear, null);
            Assert.Equal(EstadoResolucionConflicto.Conflicto, choca.Estado);
            Assert.False(string.IsNullOrWhiteSpace(choca.Mensaje));
            Assert.Equal(EstadoConflictoSincronizacion.Pendiente,
                (await db.ConflictosSincronizacion.AsNoTracking()
                    .SingleAsync(conflicto => conflicto.Id == conflictoId)).Estado);
        }

        await using (var db = CrearContextoAsync())
        {
            var mantenimiento = new EfMantenimientoBiblioteca(db);
            Assert.Equal(EstadoBorradoFicha.Borrada, await mantenimiento.BorrarFichaAsync(fichaUnoId));
            Assert.Equal(EstadoBorradoFicha.Borrada, await mantenimiento.BorrarFichaAsync(fichaDosId));
        }

        await using (var db = CrearContextoAsync())
        {
            var resultado = await ResolverAsync(db, conflictoId, AccionConflicto.Crear, null);

            Assert.Equal(EstadoResolucionConflicto.Resuelto, resultado.Estado);
            Assert.Equal("aplicado", resultado.Conflicto!.Estado);
            Assert.Equal("crear", resultado.Conflicto.AccionResolucion);
        }

        await using (var db = CrearContextoAsync())
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync();
            var obra = await db.ObrasBiblioteca.AsNoTracking().SingleAsync(otra => otra.Id == ficha.ObraId);
            Assert.Equal("Obra Crear", obra.Titulo);
            var mapeo = await db.MapeosExternos.AsNoTracking().SingleAsync();
            Assert.Equal(ficha.Id, mapeo.FichaBibliotecaId);
            Assert.Equal("dup-crear", mapeo.IdentificadorExterno);
            var conflicto = await db.ConflictosSincronizacion.AsNoTracking().SingleAsync();
            Assert.Equal(EstadoConflictoSincronizacion.Aplicado, conflicto.Estado);
        }
    }

    [Fact]
    public async Task Resolver_valida_conflicto_inexistente_ya_resuelto_y_acciones_invalidas()
    {
        await using (var db = await CrearMigradoAsync())
        {
            var inexistente = await ResolverAsync(db, Guid.NewGuid(), AccionConflicto.Descartar, null);
            Assert.Equal(EstadoResolucionConflicto.NoEncontrado, inexistente.Estado);
        }

        Guid conflictoId;
        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));
            await SincronizarAsync(db, Configuracion(), adaptador);
        }

        await using (var db = CrearContextoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1", edicion: "Cartoné"));
            await SincronizarAsync(db, Configuracion(), adaptador);
            conflictoId = await db.ConflictosSincronizacion.AsNoTracking().Select(conflicto => conflicto.Id).SingleAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var fichaId = await db.FichasBiblioteca.AsNoTracking().Select(ficha => ficha.Id).SingleAsync();

            var fichaDistinta = await ResolverAsync(db, conflictoId, AccionConflicto.Aplicar, Guid.NewGuid());
            Assert.Equal(EstadoResolucionConflicto.Invalido, fichaDistinta.Estado);
            Assert.Equal(1, await db.ConflictosSincronizacion.CountAsync(conflicto =>
                conflicto.Id == conflictoId && conflicto.Estado == EstadoConflictoSincronizacion.Pendiente));

            var crearEnCambio = await ResolverAsync(db, conflictoId, AccionConflicto.Crear, null);
            Assert.Equal(EstadoResolucionConflicto.Invalido, crearEnCambio.Estado);

            var vincularEnCambio = await ResolverAsync(db, conflictoId, AccionConflicto.Vincular, fichaId);
            Assert.Equal(EstadoResolucionConflicto.Invalido, vincularEnCambio.Estado);
            Assert.Equal(1, await db.ConflictosSincronizacion.CountAsync(conflicto =>
                conflicto.Id == conflictoId && conflicto.Estado == EstadoConflictoSincronizacion.Pendiente));

            var resolverConOtraFicha = await ResolverAsync(db, conflictoId, AccionConflicto.Aplicar, fichaId);
            Assert.Equal(EstadoResolucionConflicto.Resuelto, resolverConOtraFicha.Estado);

            var repetido = await ResolverAsync(db, conflictoId, AccionConflicto.Descartar, null);
            Assert.Equal(EstadoResolucionConflicto.Conflicto, repetido.Estado);
            Assert.Contains("resuelto", repetido.Mensaje, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Retirar_mapeo_lo_elimina_y_devuelve_false_si_no_existe()
    {
        Guid mapeoId;
        await using (var db = await CrearMigradoAsync())
        {
            var adaptador = new AdaptadorFalso();
            adaptador.Propuestas.Add(Propuesta("ext-1"));
            await SincronizarAsync(db, Configuracion(), adaptador);
            mapeoId = await db.MapeosExternos.AsNoTracking().Select(mapeo => mapeo.Id).SingleAsync();

            var sincronizacion = CrearSincronizacion(db, Configuracion(), adaptador);
            Assert.True(await sincronizacion.RetirarMapeoAsync(mapeoId));
            Assert.False(await sincronizacion.RetirarMapeoAsync(mapeoId));
            Assert.False(await sincronizacion.RetirarMapeoAsync(Guid.NewGuid()));
        }

        await using (var db = CrearContextoAsync())
        {
            Assert.Empty(await db.MapeosExternos.AsNoTracking().ToListAsync());
            Assert.Equal(1, await db.FichasBiblioteca.CountAsync());
        }
    }

    [Fact]
    public async Task Sincronizar_sin_fuentes_activas_o_con_alias_inexistente_informa_estado()
    {
        await using var db = await CrearMigradoAsync();
        var adaptador = new AdaptadorFalso();
        var vacia = new ConfiguracionFuentes([]);

        var sinActivas = await SincronizarAsync(db, vacia, adaptador);
        Assert.Equal(EstadoSolicitudSincronizacion.SinFuentesActivas, sinActivas.Estado);
        Assert.Empty(sinActivas.Ejecuciones);

        var noEncontrada = await SincronizarAsync(db, vacia, adaptador, "no-existe");
        Assert.Equal(EstadoSolicitudSincronizacion.FuenteNoEncontrada, noEncontrada.Estado);

        var inactiva = new ConfiguracionFuentes([Fuente(activa: false)]);
        var apagada = await SincronizarAsync(db, inactiva, adaptador);
        Assert.Equal(EstadoSolicitudSincronizacion.SinFuentesActivas, apagada.Estado);
        Assert.Equal(
            EstadoSolicitudSincronizacion.SinFuentesActivas,
            (await SincronizarAsync(db, inactiva, adaptador, "fuente-uno")).Estado);
    }

    [Fact]
    public async Task El_mantenimiento_marca_correccion_local_y_el_borrado_limpia_procedencia()
    {
        Guid fichaId;
        await using (var db = await CrearMigradoAsync())
        {
            var mantenimiento = new EfMantenimientoBiblioteca(db);

            var creada = await mantenimiento.CrearFichaAsync(new EntradaFichaBiblioteca(
                "Colección Mantenimiento",
                "Obra Mantenimiento",
                "Editorial M",
                1,
                "Rustica",
                EanUno));
            Assert.Equal(EstadoFichaBiblioteca.Guardada, creada.Estado);
            fichaId = creada.Ficha!.Id;
            var correccion = await db.CorreccionesLocales.AsNoTracking()
                .SingleAsync(otra => otra.FichaBibliotecaId == fichaId);
            Assert.True(correccion.TituloMarcado);
            Assert.True(correccion.CodigoMarcado);

            var actualizada = await mantenimiento.ActualizarFichaAsync(
                fichaId,
                new EntradaFichaBiblioteca(
                    "Colección Mantenimiento",
                    "Obra Mantenimiento",
                    "Editorial M",
                    1,
                    "Cartoné",
                    EanUno));
            Assert.Equal(EstadoFichaBiblioteca.Guardada, actualizada.Estado);

            var importada = await mantenimiento.ImportarAsync(
            [
                new FilaImportacionBiblioteca(
                    2,
                    "Colección Importada",
                    "Obra Importada",
                    "Editorial M",
                    "2",
                    "Rustica",
                    EanDos),
            ]);
            Assert.True(importada.Importada);
            Assert.Equal(1, importada.Creadas);
            var fichaImportada = await db.FichasBiblioteca.AsNoTracking()
                .SingleAsync(otra => otra.CodigoEan == new CodigoEan(EanDos));
            Assert.True(await db.CorreccionesLocales.AsNoTracking()
                .AnyAsync(otra => otra.FichaBibliotecaId == fichaImportada.Id));

            var mapeo = new MapeoExterno(
                Guid.NewGuid(),
                fichaId,
                "fuente-uno",
                "ext-mantenimiento",
                "https://origen.example.test/producto/ext-mantenimiento",
                "huella-mantenimiento",
                DateTime.UtcNow);
            db.MapeosExternos.Add(mapeo);
            db.AsociacionesCuenta.Add(new AsociacionCuenta(
                Guid.NewGuid(),
                "cuenta-mantenimiento",
                fichaId,
                tengo: true,
                leido: false));
            await db.SaveChangesAsync();
        }

        await using (var db = CrearContextoAsync())
        {
            var mantenimiento = new EfMantenimientoBiblioteca(db);
            var borrada = await mantenimiento.BorrarFichaAsync(fichaId);
            Assert.Equal(EstadoBorradoFicha.Borrada, borrada);
        }

        await using (var db = CrearContextoAsync())
        {
            Assert.False(await db.FichasBiblioteca.AsNoTracking()
                .AnyAsync(ficha => ficha.CodigoEan == new CodigoEan(EanUno)));
            Assert.False(await db.CorreccionesLocales.AsNoTracking()
                .AnyAsync(otra => otra.FichaBibliotecaId == fichaId));
            Assert.Empty(await db.MapeosExternos.AsNoTracking().ToListAsync());
            Assert.Empty(await db.AsociacionesCuenta.AsNoTracking().ToListAsync());
            Assert.Equal(1, await db.FichasBiblioteca.CountAsync());
            Assert.Equal(1, await db.CorreccionesLocales.CountAsync());
        }
    }

    [Fact]
    public async Task La_importacion_que_corrige_una_ficha_marca_su_correccion_local()
    {
        Guid fichaId;
        await using (var db = await CrearMigradoAsync())
        {
            var coleccion = new ColeccionBiblioteca(Guid.NewGuid(), "Colección Importar");
            var obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, "Obra Importar");
            var ficha = new FichaBiblioteca(
                Guid.NewGuid(),
                obra.Id,
                "Editorial I",
                1,
                "Rustica",
                new CodigoEan(EanUno));
            db.ColeccionesBiblioteca.Add(coleccion);
            db.ObrasBiblioteca.Add(obra);
            db.FichasBiblioteca.Add(ficha);
            await db.SaveChangesAsync();
            fichaId = ficha.Id;

            var mantenimiento = new EfMantenimientoBiblioteca(db);
            var resultado = await mantenimiento.ImportarAsync(
            [
                new FilaImportacionBiblioteca(
                    1,
                    "Colección Importar",
                    "Obra Importar",
                    "Editorial I",
                    "1",
                    "Cartoné",
                    EanUno),
            ]);

            Assert.True(resultado.Importada);
            Assert.Equal(0, resultado.Creadas);
            Assert.Equal(1, resultado.Corregidas);
        }

        await using (var db = CrearContextoAsync())
        {
            var ficha = await db.FichasBiblioteca.AsNoTracking().SingleAsync();
            Assert.Equal(fichaId, ficha.Id);
            Assert.Equal("Cartoné", ficha.Edicion);
            var correccion = await db.CorreccionesLocales.AsNoTracking()
                .SingleAsync(otra => otra.FichaBibliotecaId == fichaId);
            Assert.True(correccion.EdicionMarcada);
            Assert.True(correccion.TituloMarcado);
        }
    }

    private static FuenteExternaConfig Fuente(string alias = "fuente-uno", bool activa = true) =>
        new(
            alias,
            ProcedenciaTextos.ApiJson,
            FormatoFuenteExterna.ApiJson,
            "https://origen.example.test/api",
            Activa: activa);

    private static ConfiguracionFuentes Configuracion() => new([Fuente()]);

    private static PropuestaFuente Propuesta(
        string identificador,
        string titulo = "Obra Uno",
        string coleccion = "Coleccion Uno",
        string editorial = "Editorial Uno",
        string? numero = "1",
        string? edicion = "Rustica",
        string? codigo = null) =>
        new(
            identificador,
            $"https://origen.example.test/producto/{identificador}",
            coleccion,
            titulo,
            editorial,
            numero,
            edicion,
            codigo);

    private static EfCatalogoSincronizacion CrearSincronizacion(
        ComictecaDbContext db,
        IConfiguracionFuentes configuracion,
        IAdaptadorFuente adaptador) =>
        new(db, configuracion, [adaptador], new NormalizadorCodigoApi(), new DescargadorNoUsado());

    private static async Task<ResultadoSincronizacion> SincronizarAsync(
        ComictecaDbContext db,
        IConfiguracionFuentes configuracion,
        IAdaptadorFuente adaptador,
        string? alias = null) =>
        await CrearSincronizacion(db, configuracion, adaptador).SincronizarAsync(alias);

    private static async Task<ResultadoResolucionConflicto> ResolverAsync(
        ComictecaDbContext db,
        Guid conflictoId,
        AccionConflicto accion,
        Guid? fichaId)
    {
        var sincronizacion = CrearSincronizacion(db, Configuracion(), new AdaptadorFalso());
        return await sincronizacion.ResolverConflictoAsync(conflictoId, accion, fichaId);
    }

    private async Task<ComictecaDbContext> CrearMigradoAsync()
    {
        var db = CrearContextoAsync();
        await db.Database.MigrateAsync();
        return db;
    }

    private ComictecaDbContext CrearContextoAsync() =>
        new(new DbContextOptionsBuilder<ComictecaDbContext>()
            .UseSqlite($"Data Source={_ruta}")
            .Options);

    private sealed class AdaptadorFalso : IAdaptadorFuente
    {
        public FormatoFuenteExterna Formato => FormatoFuenteExterna.ApiJson;

        public List<PropuestaFuente> Propuestas { get; } = [];

        public Exception? Error { get; set; }

        public Task<IReadOnlyList<PropuestaFuente>> LeerAsync(
            FuenteExternaConfig fuente,
            IDescargadorFuente descargador,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Error is not null)
            {
                return Task.FromException<IReadOnlyList<PropuestaFuente>>(Error);
            }

            return Task.FromResult<IReadOnlyList<PropuestaFuente>>(Propuestas.ToList());
        }
    }

    private sealed class DescargadorNoUsado : IDescargadorFuente
    {
        public Task<DescargaFuente> DescargarAsync(
            Uri url,
            FuenteExternaConfig fuente,
            CancellationToken cancellationToken = default) =>
            Task.FromException<DescargaFuente>(
                new InvalidOperationException("La prueba no debe descargar de la red."));
    }
}
