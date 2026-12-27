using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Sincronización transaccional de fuentes externas contra el Catálogo local.
/// La descarga y el análisis ocurren fuera de la transacción; la aplicación de
/// una fuente entra entera o no deja cambios. Conserva los mapeos obsoletos, las
/// asociaciones de cuenta y las correcciones locales sin sobrescribirlas.
/// </summary>
public sealed class EfCatalogoSincronizacion(
    ComictecaDbContext db,
    IConfiguracionFuentes configuracion,
    IEnumerable<IAdaptadorFuente> adaptadores,
    INormalizadorCodigo normalizador,
    IDescargadorFuente descargador) : ISincronizacionCatalogo
{
    private readonly IReadOnlyList<IAdaptadorFuente> _adaptadores = adaptadores.ToList();

    public async Task<ResultadoSincronizacion> SincronizarAsync(
        string? aliasFuente,
        CancellationToken cancellationToken = default)
    {
        List<FuenteExternaConfig> fuentes;
        if (!string.IsNullOrWhiteSpace(aliasFuente))
        {
            var fuente = configuracion.Obtener(aliasFuente);
            if (fuente is null)
            {
                return new ResultadoSincronizacion(EstadoSolicitudSincronizacion.FuenteNoEncontrada, []);
            }

            if (!fuente.Activa)
            {
                return new ResultadoSincronizacion(EstadoSolicitudSincronizacion.SinFuentesActivas, []);
            }

            fuentes = [fuente];
        }
        else
        {
            fuentes = configuracion.Listar().Where(fuente => fuente.Activa).ToList();
            if (fuentes.Count == 0)
            {
                return new ResultadoSincronizacion(EstadoSolicitudSincronizacion.SinFuentesActivas, []);
            }
        }

        var ejecuciones = new List<EjecucionSincronizacionDto>(fuentes.Count);
        foreach (var fuente in fuentes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ejecuciones.Add(await SincronizarFuenteAsync(fuente, cancellationToken));
        }

        return new ResultadoSincronizacion(EstadoSolicitudSincronizacion.Ejecutada, ejecuciones);
    }

    public async Task<ResultadoResolucionConflicto> ResolverConflictoAsync(
        Guid conflictoId,
        AccionConflicto accion,
        Guid? fichaId,
        CancellationToken cancellationToken = default)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var conflicto = await db.ConflictosSincronizacion
            .SingleOrDefaultAsync(otro => otro.Id == conflictoId, cancellationToken);
        if (conflicto is null)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.NoEncontrado,
                null,
                "El conflicto no existe.");
        }

        if (conflicto.Estado != EstadoConflictoSincronizacion.Pendiente)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Conflicto,
                ProcedenciaMapeo.Dto(conflicto),
                "El conflicto ya está resuelto.");
        }

        var ahora = DateTime.UtcNow;
        switch (accion)
        {
            case AccionConflicto.Descartar:
                conflicto.MarcarDescartado(ahora, ProcedenciaTextos.De(AccionConflicto.Descartar));
                return await GuardarConflictoAsync(transaccion, conflicto, cancellationToken);

            case AccionConflicto.Vincular:
                return await VincularAsync(conflicto, fichaId, ahora, transaccion, cancellationToken);

            case AccionConflicto.Crear:
                return await CrearDesdeConflictoAsync(conflicto, fichaId, ahora, transaccion, cancellationToken);

            case AccionConflicto.Aplicar:
                return await AplicarConflictoAsync(conflicto, fichaId, ahora, transaccion, cancellationToken);

            default:
                await DescartarCambiosAsync(transaccion, cancellationToken);
                return new ResultadoResolucionConflicto(
                    EstadoResolucionConflicto.Invalido,
                    ProcedenciaMapeo.Dto(conflicto),
                    "La acción indicada no es válida.");
        }
    }

    public async Task<bool> RetirarMapeoAsync(Guid mapeoId, CancellationToken cancellationToken = default)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        var mapeo = await db.MapeosExternos
            .SingleOrDefaultAsync(otro => otro.Id == mapeoId, cancellationToken);
        if (mapeo is null)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return false;
        }

        db.MapeosExternos.Remove(mapeo);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            await DescartarCambiosAsync(transaccion, CancellationToken.None);
            return false;
        }
    }

    private async Task<EjecucionSincronizacionDto> SincronizarFuenteAsync(
        FuenteExternaConfig fuente,
        CancellationToken cancellationToken)
    {
        var inicio = DateTime.UtcNow;
        var alias = ConfiguracionFuentes.NormalizarAlias(fuente.Alias);
        try
        {
            var adaptador = fuente.Formato is null
                ? null
                : _adaptadores.FirstOrDefault(otro => otro.Formato == fuente.Formato.Value);
            if (adaptador is null)
            {
                var mensaje = fuente.Formato is null
                    ? "La fuente externa no tiene un formato válido configurado."
                    : "No hay un adaptador para el formato de la fuente externa.";
                throw new ErrorFuenteExterna(mensaje);
            }

            var propuestas = await adaptador.LeerAsync(fuente, descargador, cancellationToken);
            var candidatos = new List<CandidatoFuente>(propuestas.Count);
            var invalidos = 0;
            foreach (var propuesta in propuestas)
            {
                if (TryNormalizar(propuesta, fuente, out var candidato))
                {
                    candidatos.Add(candidato);
                }
                else
                {
                    invalidos++;
                }
            }

            return await AplicarFuenteAsync(
                fuente,
                alias,
                adaptador.Formato,
                propuestas.Count,
                candidatos,
                invalidos,
                inicio,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ErrorFuenteExterna excepcion)
        {
            return await RegistrarFalloAsync(fuente, alias, inicio, excepcion.Message, cancellationToken);
        }
        catch (JsonException)
        {
            return await RegistrarFalloAsync(
                fuente,
                alias,
                inicio,
                "La fuente externa no devolvió un formato válido.",
                cancellationToken);
        }
        catch (XmlException)
        {
            return await RegistrarFalloAsync(
                fuente,
                alias,
                inicio,
                "La fuente externa no devolvió un formato válido.",
                cancellationToken);
        }
        catch (RegexMatchTimeoutException)
        {
            return await RegistrarFalloAsync(
                fuente,
                alias,
                inicio,
                "El análisis de la fuente externa tardó demasiado.",
                cancellationToken);
        }
        catch (DbUpdateException)
        {
            return await RegistrarFalloAsync(
                fuente,
                alias,
                inicio,
                "No se pudo guardar la sincronización; no se aplicó ningún cambio.",
                cancellationToken);
        }
        catch (ArgumentException)
        {
            return await RegistrarFalloAsync(
                fuente,
                alias,
                inicio,
                "La fuente externa devolvió datos no válidos.",
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return await RegistrarFalloAsync(
                fuente,
                alias,
                inicio,
                "No se pudo aplicar la sincronización; no se aplicó ningún cambio.",
                cancellationToken);
        }
    }

    private async Task<EjecucionSincronizacionDto> AplicarFuenteAsync(
        FuenteExternaConfig fuente,
        string alias,
        FormatoFuenteExterna formato,
        int leidos,
        IReadOnlyList<CandidatoFuente> candidatos,
        int invalidos,
        DateTime inicio,
        CancellationToken cancellationToken)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var fecha = DateTime.UtcNow;
            var fuenteEntidad = await db.FuentesCatalogo
                .SingleOrDefaultAsync(otra => otra.Alias == alias, cancellationToken);
            if (fuenteEntidad is null)
            {
                fuenteEntidad = new FuenteCatalogo(Guid.NewGuid(), alias, formato, fuente.Activa);
                db.FuentesCatalogo.Add(fuenteEntidad);
            }
            else
            {
                fuenteEntidad.ActualizarConfiguracion(formato, fuente.Activa);
            }

            var estado = new EstadoSincronizacion(
                db,
                alias,
                fecha,
                await db.ColeccionesBiblioteca.ToListAsync(cancellationToken),
                await db.ObrasBiblioteca.ToListAsync(cancellationToken),
                await db.FichasBiblioteca.ToListAsync(cancellationToken),
                await db.MapeosExternos.Where(mapeo => mapeo.AliasFuente == alias).ToListAsync(cancellationToken),
                await db.CorreccionesLocales.ToListAsync(cancellationToken),
                await db.ConflictosSincronizacion
                    .Where(conflicto => conflicto.AliasFuente == alias
                        && conflicto.Estado == EstadoConflictoSincronizacion.Pendiente)
                    .ToListAsync(cancellationToken),
                await db.Tomos
                    .Where(tomo => tomo.FichaBibliotecaId.HasValue)
                    .ToListAsync(cancellationToken));

            foreach (var candidato in candidatos)
            {
                estado.Procesar(candidato);
            }

            estado.MarcarObsoletos();

            var fin = DateTime.UtcNow;
            var ejecucion = new EjecucionSincronizacion(Guid.NewGuid(), alias, inicio);
            ejecucion.Completar(
                fin,
                leidos,
                estado.Nuevas,
                estado.Actualizadas,
                estado.ConflictosCreados,
                estado.Obsoletos,
                invalidos);
            db.EjecucionesSincronizacion.Add(ejecucion);
            fuenteEntidad.RegistrarCorrecta(fin);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return ProcedenciaMapeo.Dto(ejecucion);
        }
        catch (DbUpdateException)
        {
            await DescartarCambiosAsync(transaccion, CancellationToken.None);
            throw;
        }
    }

    private async Task<EjecucionSincronizacionDto> RegistrarFalloAsync(
        FuenteExternaConfig fuente,
        string alias,
        DateTime inicio,
        string mensaje,
        CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var ahora = DateTime.UtcNow;
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var fuenteEntidad = await db.FuentesCatalogo
                .SingleOrDefaultAsync(otra => otra.Alias == alias, cancellationToken);
            if (fuenteEntidad is null)
            {
                fuenteEntidad = new FuenteCatalogo(
                    Guid.NewGuid(),
                    alias,
                    fuente.Formato ?? FormatoFuenteExterna.ApiJson,
                    fuente.Activa);
                db.FuentesCatalogo.Add(fuenteEntidad);
            }
            else if (fuente.Formato is not null)
            {
                fuenteEntidad.ActualizarConfiguracion(fuente.Formato.Value, fuente.Activa);
            }

            fuenteEntidad.RegistrarError(ahora, mensaje);
            var ejecucion = new EjecucionSincronizacion(Guid.NewGuid(), alias, inicio);
            ejecucion.Fallar(ahora, mensaje);
            db.EjecucionesSincronizacion.Add(ejecucion);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return ProcedenciaMapeo.Dto(ejecucion);
        }
        catch (DbUpdateException)
        {
            await DescartarCambiosAsync(transaccion, CancellationToken.None);
            throw new InvalidOperationException("No se pudo registrar el resultado de la sincronización.");
        }
    }

    private bool TryNormalizar(
        PropuestaFuente propuesta,
        FuenteExternaConfig fuente,
        out CandidatoFuente candidato)
    {
        candidato = default!;
        var titulo = Limpiar(propuesta.Titulo);
        if (titulo is null || titulo.Length > ObraBiblioteca.TituloMaximo)
        {
            return false;
        }

        var editorial = Limpiar(propuesta.Editorial) ?? Limpiar(fuente.EditorialPorDefecto);
        if (editorial is null || editorial.Length > FichaBiblioteca.EditorialMaxima)
        {
            return false;
        }

        var coleccion = Limpiar(propuesta.Coleccion) ?? Limpiar(fuente.ColeccionPorDefecto);
        if (coleccion is null || coleccion.Length > ColeccionBiblioteca.NombreMaximo)
        {
            return false;
        }

        int? numero = null;
        var textoNumero = Limpiar(propuesta.Numero);
        if (textoNumero is not null)
        {
            if (!int.TryParse(
                    textoNumero,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var numeroLeido) ||
                numeroLeido <= 0)
            {
                return false;
            }

            numero = numeroLeido;
        }

        var edicion = Limpiar(propuesta.Edicion);
        if (edicion is not null && edicion.Length > FichaBiblioteca.EdicionMaxima)
        {
            return false;
        }

        string? codigo = null;
        var textoCodigo = Limpiar(propuesta.Codigo);
        if (textoCodigo is not null)
        {
            if (!normalizador.TryNormalizar(textoCodigo, out codigo, out _) || codigo is null)
            {
                return false;
            }
        }

        var identificador = Limpiar(propuesta.Identificador);
        if (identificador is null || identificador.Length > MapeoExterno.IdentificadorMaximo)
        {
            return false;
        }

        string? url = null;
        if (!string.IsNullOrWhiteSpace(propuesta.Url))
        {
            try
            {
                url = MapeoExterno.NormalizarUrl(propuesta.Url);
            }
            catch (ArgumentException)
            {
                url = null;
            }
        }

        candidato = new CandidatoFuente(
            identificador,
            url,
            coleccion,
            titulo,
            editorial,
            numero,
            edicion,
            codigo,
            HuellaFuente.Calcular(coleccion, titulo, editorial, numero, edicion, codigo));
        return true;
    }

    private async Task<ResultadoResolucionConflicto> VincularAsync(
        ConflictoSincronizacion conflicto,
        Guid? fichaId,
        DateTime ahora,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion,
        CancellationToken cancellationToken)
    {
        if (fichaId is null || fichaId == Guid.Empty)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Invalido,
                ProcedenciaMapeo.Dto(conflicto),
                "Para vincular el conflicto hay que indicar la ficha.");
        }

        if (conflicto.Tipo != TipoConflictoSincronizacion.PosibleDuplicado)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Invalido,
                ProcedenciaMapeo.Dto(conflicto),
                "La acción vincular solo se aplica a conflictos por posible duplicado.");
        }

        var ficha = await db.FichasBiblioteca
            .SingleOrDefaultAsync(otra => otra.Id == fichaId.Value, cancellationToken);
        if (ficha is null)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Invalido,
                ProcedenciaMapeo.Dto(conflicto),
                "La ficha indicada no existe en la Biblioteca.");
        }

        await GuardarMapeoAsync(conflicto, ficha.Id, ahora, cancellationToken);
        conflicto.MarcarAplicado(ahora, ProcedenciaTextos.De(AccionConflicto.Vincular));
        return await GuardarConflictoAsync(transaccion, conflicto, cancellationToken);
    }

    private async Task<ResultadoResolucionConflicto> CrearDesdeConflictoAsync(
        ConflictoSincronizacion conflicto,
        Guid? fichaId,
        DateTime ahora,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion,
        CancellationToken cancellationToken)
    {
        if (fichaId is not null)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Invalido,
                ProcedenciaMapeo.Dto(conflicto),
                "La acción crear no admite una ficha destino.");
        }

        if (conflicto.Tipo != TipoConflictoSincronizacion.PosibleDuplicado)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Invalido,
                ProcedenciaMapeo.Dto(conflicto),
                "La acción crear solo se aplica a conflictos por posible duplicado.");
        }

        var estado = await CargarEstadoResolucionAsync(conflicto, ahora, cancellationToken);
        var (ficha, motivo) = estado.CrearFichaDesdeConflicto(conflicto);
        if (ficha is null)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Conflicto,
                ProcedenciaMapeo.Dto(conflicto),
                motivo);
        }

        await GuardarMapeoAsync(conflicto, ficha.Id, ahora, cancellationToken);
        conflicto.MarcarAplicado(ahora, ProcedenciaTextos.De(AccionConflicto.Crear));
        return await GuardarConflictoAsync(transaccion, conflicto, cancellationToken);
    }

    private async Task<ResultadoResolucionConflicto> AplicarConflictoAsync(
        ConflictoSincronizacion conflicto,
        Guid? fichaId,
        DateTime ahora,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion,
        CancellationToken cancellationToken)
    {
        if (fichaId is not null && fichaId != conflicto.FichaBibliotecaId)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Invalido,
                ProcedenciaMapeo.Dto(conflicto),
                "La ficha indicada no coincide con la ficha del conflicto.");
        }

        if (conflicto.FichaBibliotecaId is null)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Invalido,
                ProcedenciaMapeo.Dto(conflicto),
                "El conflicto no tiene una ficha destino; usa vincular o crear.");
        }

        var estado = await CargarEstadoResolucionAsync(conflicto, ahora, cancellationToken);
        if (!estado.FichasPorId.TryGetValue(conflicto.FichaBibliotecaId.Value, out var ficha))
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Invalido,
                ProcedenciaMapeo.Dto(conflicto),
                "La ficha destino ya no existe en la Biblioteca.");
        }

        var (aplicado, motivo) = estado.AplicarPropuesta(ficha, conflicto);
        if (!aplicado)
        {
            await DescartarCambiosAsync(transaccion, cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Conflicto,
                ProcedenciaMapeo.Dto(conflicto),
                motivo);
        }

        await GuardarMapeoAsync(conflicto, ficha.Id, ahora, cancellationToken);
        conflicto.MarcarAplicado(ahora, ProcedenciaTextos.De(AccionConflicto.Aplicar));
        return await GuardarConflictoAsync(transaccion, conflicto, cancellationToken);
    }

    private async Task<EstadoSincronizacion> CargarEstadoResolucionAsync(
        ConflictoSincronizacion conflicto,
        DateTime ahora,
        CancellationToken cancellationToken)
    {
        return new EstadoSincronizacion(
            db,
            conflicto.AliasFuente,
            ahora,
            await db.ColeccionesBiblioteca.ToListAsync(cancellationToken),
            await db.ObrasBiblioteca.ToListAsync(cancellationToken),
            await db.FichasBiblioteca.ToListAsync(cancellationToken),
            await db.MapeosExternos
                .Where(mapeo => mapeo.AliasFuente == conflicto.AliasFuente)
                .ToListAsync(cancellationToken),
            await db.CorreccionesLocales.ToListAsync(cancellationToken),
            await db.ConflictosSincronizacion
                .Where(otro => otro.AliasFuente == conflicto.AliasFuente
                    && otro.Estado == EstadoConflictoSincronizacion.Pendiente)
                .ToListAsync(cancellationToken),
            await db.Tomos
                .Where(tomo => tomo.FichaBibliotecaId.HasValue)
                .ToListAsync(cancellationToken));
    }

    private async Task GuardarMapeoAsync(
        ConflictoSincronizacion conflicto,
        Guid fichaId,
        DateTime ahora,
        CancellationToken cancellationToken)
    {
        var mapeo = await db.MapeosExternos.SingleOrDefaultAsync(
            otro => otro.AliasFuente == conflicto.AliasFuente
                && otro.IdentificadorExterno == conflicto.IdentificadorExterno,
            cancellationToken);
        if (mapeo is null)
        {
            db.MapeosExternos.Add(new MapeoExterno(
                Guid.NewGuid(),
                fichaId,
                conflicto.AliasFuente,
                conflicto.IdentificadorExterno,
                conflicto.UrlOrigen,
                conflicto.Huella,
                ahora));
            return;
        }

        if (mapeo.FichaBibliotecaId != fichaId)
        {
            mapeo.ReasignarFicha(fichaId);
        }

        mapeo.Actualizar(conflicto.UrlOrigen, conflicto.Huella, ahora);
    }

    private async Task<ResultadoResolucionConflicto> GuardarConflictoAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion,
        ConflictoSincronizacion conflicto,
        CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Resuelto,
                ProcedenciaMapeo.Dto(conflicto),
                null);
        }
        catch (DbUpdateException)
        {
            await DescartarCambiosAsync(transaccion, CancellationToken.None);
            return new ResultadoResolucionConflicto(
                EstadoResolucionConflicto.Conflicto,
                ProcedenciaMapeo.Dto(conflicto),
                "No se pudo guardar la resolución: choca con otra ficha o con un tomo enlazado.");
        }
    }

    private async Task DescartarCambiosAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion,
        CancellationToken cancellationToken)
    {
        await transaccion.RollbackAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    private static string? Limpiar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static bool Iguales(string? izquierdo, string? derecho) =>
        string.Equals(izquierdo?.Trim(), derecho?.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IgualesOpcional(string? izquierdo, string? derecho) =>
        string.Equals(
            string.IsNullOrWhiteSpace(izquierdo) ? string.Empty : izquierdo.Trim(),
            string.IsNullOrWhiteSpace(derecho) ? string.Empty : derecho.Trim(),
            StringComparison.OrdinalIgnoreCase);

    private sealed record CandidatoFuente(
        string Identificador,
        string? Url,
        string Coleccion,
        string Titulo,
        string Editorial,
        int? Numero,
        string? Edicion,
        string? Codigo,
        string Huella);

    private sealed class EstadoSincronizacion
    {
        private readonly ComictecaDbContext _db;
        private readonly string _alias;
        private readonly DateTime _fecha;
        private readonly List<MapeoExterno> _mapeos;
        private readonly List<Tomo> _tomos;
        private readonly HashSet<Guid> _vistos = [];
        private readonly List<ColeccionBiblioteca> _colecciones;
        private readonly List<ObraBiblioteca> _obras;
        private readonly List<FichaBiblioteca> _fichas;

        public EstadoSincronizacion(
            ComictecaDbContext db,
            string alias,
            DateTime fecha,
            List<ColeccionBiblioteca> colecciones,
            List<ObraBiblioteca> obras,
            List<FichaBiblioteca> fichas,
            List<MapeoExterno> mapeos,
            List<CorreccionLocal> correcciones,
            List<ConflictoSincronizacion> conflictosPendientes,
            List<Tomo> tomos)
        {
            _db = db;
            _alias = alias;
            _fecha = fecha;
            _colecciones = colecciones;
            _obras = obras;
            _fichas = fichas;
            _mapeos = mapeos;
            _tomos = tomos;
            ColeccionesPorId = colecciones.ToDictionary(coleccion => coleccion.Id);
            ObrasPorId = obras.ToDictionary(obra => obra.Id);
            FichasPorId = fichas.ToDictionary(ficha => ficha.Id);
            CorreccionesPorFicha = correcciones.ToDictionary(correccion => correccion.FichaBibliotecaId);
            MapeosPorIdentificador = mapeos.ToDictionary(
                mapeo => mapeo.IdentificadorExterno,
                StringComparer.Ordinal);
            ConflictosPendientesPorIdentificador = conflictosPendientes
                .GroupBy(conflicto => conflicto.IdentificadorExterno, StringComparer.Ordinal)
                .ToDictionary(grupo => grupo.Key, grupo => grupo.First(), StringComparer.Ordinal);
        }

        public int Nuevas { get; private set; }

        public int Actualizadas { get; private set; }

        public int ConflictosCreados { get; private set; }

        public int Obsoletos { get; private set; }

        public Dictionary<Guid, ColeccionBiblioteca> ColeccionesPorId { get; }

        public Dictionary<Guid, ObraBiblioteca> ObrasPorId { get; }

        public Dictionary<Guid, FichaBiblioteca> FichasPorId { get; }

        public Dictionary<Guid, CorreccionLocal> CorreccionesPorFicha { get; }

        public Dictionary<string, MapeoExterno> MapeosPorIdentificador { get; }

        public Dictionary<string, ConflictoSincronizacion> ConflictosPendientesPorIdentificador { get; }

        public void Procesar(CandidatoFuente candidato)
        {
            if (MapeosPorIdentificador.TryGetValue(candidato.Identificador, out var mapeo))
            {
                var huellaIgual = string.Equals(mapeo.Huella, candidato.Huella, StringComparison.Ordinal);
                var estabaObsoleta = mapeo.Obsoleta;
                mapeo.Actualizar(candidato.Url, candidato.Huella, _fecha);
                _vistos.Add(mapeo.Id);
                if ((estabaObsoleta || !huellaIgual) &&
                    FichasPorId.TryGetValue(mapeo.FichaBibliotecaId, out var fichaMapeada))
                {
                    EvaluarCambios(fichaMapeada, candidato);
                }

                return;
            }

            FichaBiblioteca? objetivo = null;
            if (candidato.Codigo is not null)
            {
                objetivo = _fichas.FirstOrDefault(ficha =>
                    string.Equals(ficha.CodigoEan?.Valor, candidato.Codigo, StringComparison.Ordinal));
            }

            if (objetivo is null)
            {
                var candidatos = BuscarCandidatos(candidato);
                if (candidatos.Count > 1)
                {
                    CrearOActualizarConflicto(
                        candidato,
                        TipoConflictoSincronizacion.PosibleDuplicado,
                        null,
                        candidatos.Select(ficha => ficha.Id).ToList());
                    return;
                }

                if (candidatos.Count == 1)
                {
                    objetivo = candidatos[0];
                }
            }

            if (objetivo is not null)
            {
                var nuevoMapeo = new MapeoExterno(
                    Guid.NewGuid(),
                    objetivo.Id,
                    _alias,
                    candidato.Identificador,
                    candidato.Url,
                    candidato.Huella,
                    _fecha);
                _db.MapeosExternos.Add(nuevoMapeo);
                _mapeos.Add(nuevoMapeo);
                MapeosPorIdentificador[candidato.Identificador] = nuevoMapeo;
                _vistos.Add(nuevoMapeo.Id);
                CerrarDuplicadoPendiente(candidato, objetivo);
                EvaluarCambios(objetivo, candidato);
                return;
            }

            CrearFichaNueva(candidato);
        }

        public void MarcarObsoletos()
        {
            foreach (var mapeo in _mapeos)
            {
                if (_vistos.Contains(mapeo.Id) || mapeo.Obsoleta)
                {
                    continue;
                }

                mapeo.MarcarObsoleta(_fecha);
                Obsoletos++;
            }
        }

        public (FichaBiblioteca? Ficha, string? Motivo) CrearFichaDesdeConflicto(ConflictoSincronizacion conflicto)
        {
            if (conflicto.CodigoEan is not null &&
                _fichas.Any(ficha =>
                    string.Equals(ficha.CodigoEan?.Valor, conflicto.CodigoEan.Valor, StringComparison.Ordinal)))
            {
                return (null, "El código EAN ya está asignado a otra ficha de la Biblioteca.");
            }

            var coleccion = ObtenerOCrearColeccion(conflicto.Coleccion);
            var obra = ObtenerOCrearObra(coleccion.Id, conflicto.Titulo);
            if (_fichas.Any(ficha => ficha.ObraId == obra.Id &&
                    ClaveIgual(ficha, conflicto.Editorial, conflicto.Numero, conflicto.Edicion)))
            {
                return (null, "Ya existe una ficha con la misma obra, editorial, número y edición en la Biblioteca.");
            }

            var ficha = new FichaBiblioteca(
                Guid.NewGuid(),
                obra.Id,
                conflicto.Editorial,
                conflicto.Numero,
                conflicto.Edicion,
                conflicto.CodigoEan);
            _db.FichasBiblioteca.Add(ficha);
            _fichas.Add(ficha);
            FichasPorId[ficha.Id] = ficha;
            return (ficha, null);
        }

        public (bool Aplicado, string? Motivo) AplicarPropuesta(
            FichaBiblioteca ficha,
            ConflictoSincronizacion conflicto)
        {
            var nuevoNumero = conflicto.Numero ?? ficha.Numero;
            var nuevaEdicion = conflicto.Edicion ?? ficha.Edicion;
            var nuevoCodigo = conflicto.CodigoEan ?? ficha.CodigoEan;
            var obraAnterior = ObrasPorId[ficha.ObraId];
            var coleccionAnterior = ColeccionesPorId[obraAnterior.ColeccionId];

            if (_fichas.Any(otra => otra.Id != ficha.Id &&
                    ClaveIgual(otra, conflicto.Editorial, nuevoNumero, nuevaEdicion) &&
                    TituloYColeccionIguales(otra, conflicto.Titulo, conflicto.Coleccion)))
            {
                return (false, "Ya existe otra ficha con la misma obra, editorial, número y edición en la Biblioteca.");
            }

            if (nuevoCodigo is not null)
            {
                if (_fichas.Any(otra => otra.Id != ficha.Id &&
                        string.Equals(otra.CodigoEan?.Valor, nuevoCodigo.Valor, StringComparison.Ordinal)))
                {
                    return (false, "El código EAN ya está asignado a otra ficha de la Biblioteca.");
                }

                if (_tomos.Any(tomo => tomo.FichaBibliotecaId != ficha.Id &&
                        string.Equals(tomo.Codigo?.Valor, nuevoCodigo.Valor, StringComparison.Ordinal)))
                {
                    return (false, "El código EAN ya está vinculado a otro tomo de la colección.");
                }
            }

            var coleccionDestino = ObtenerOCrearColeccion(conflicto.Coleccion);
            var obraDestino = ObtenerOCrearObra(coleccionDestino.Id, conflicto.Titulo);
            if (obraDestino.Id != obraAnterior.Id &&
                _fichas.Any(otra => otra.Id != ficha.Id &&
                    otra.ObraId == obraDestino.Id &&
                    ClaveIgual(otra, conflicto.Editorial, nuevoNumero, nuevaEdicion)))
            {
                return (false, "Ya existe otra ficha con la misma obra, editorial, número y edición en la Biblioteca.");
            }

            var entrada = _db.Entry(ficha);
            entrada.Property(otra => otra.ObraId).CurrentValue = obraDestino.Id;
            entrada.Property(otra => otra.ObraId).IsModified = true;
            entrada.Property(otra => otra.Editorial).CurrentValue = conflicto.Editorial;
            entrada.Property(otra => otra.Editorial).IsModified = true;
            entrada.Property(otra => otra.Numero).CurrentValue = nuevoNumero;
            entrada.Property(otra => otra.Numero).IsModified = true;
            entrada.Property(otra => otra.Edicion).CurrentValue = nuevaEdicion;
            entrada.Property(otra => otra.Edicion).IsModified = true;
            entrada.Property(otra => otra.CodigoEan).CurrentValue = nuevoCodigo;
            entrada.Property(otra => otra.CodigoEan).IsModified = true;

            foreach (var tomo in _tomos.Where(tomo => tomo.FichaBibliotecaId == ficha.Id))
            {
                var entradaTomo = _db.Entry(tomo);
                entradaTomo.Property(otro => otro.Codigo).CurrentValue = nuevoCodigo;
                entradaTomo.Property(otro => otro.Codigo).IsModified = true;
            }

            LimpiarObraAnterior(ficha, obraAnterior, coleccionAnterior, obraDestino, coleccionDestino);

            if (CorreccionesPorFicha.TryGetValue(ficha.Id, out var correccion))
            {
                correccion.LimpiarTitulo();
                correccion.LimpiarColeccion();
                correccion.LimpiarEditorial();
                if (conflicto.Numero is not null)
                {
                    correccion.LimpiarNumero();
                }

                if (conflicto.Edicion is not null)
                {
                    correccion.LimpiarEdicion();
                }

                if (conflicto.CodigoEan is not null)
                {
                    correccion.LimpiarCodigo();
                }

                if (!correccion.TieneAlgunCampo)
                {
                    _db.CorreccionesLocales.Remove(correccion);
                    CorreccionesPorFicha.Remove(ficha.Id);
                }
            }

            return (true, null);
        }

        private void CrearFichaNueva(CandidatoFuente candidato)
        {
            var coleccion = ObtenerOCrearColeccion(candidato.Coleccion);
            var obra = ObtenerOCrearObra(coleccion.Id, candidato.Titulo);
            var codigo = candidato.Codigo is null ? null : new CodigoEan(candidato.Codigo);
            var ficha = new FichaBiblioteca(
                Guid.NewGuid(),
                obra.Id,
                candidato.Editorial,
                candidato.Numero,
                candidato.Edicion,
                codigo);
            _db.FichasBiblioteca.Add(ficha);
            _fichas.Add(ficha);
            FichasPorId[ficha.Id] = ficha;

            var mapeo = new MapeoExterno(
                Guid.NewGuid(),
                ficha.Id,
                _alias,
                candidato.Identificador,
                candidato.Url,
                candidato.Huella,
                _fecha);
            _db.MapeosExternos.Add(mapeo);
            _mapeos.Add(mapeo);
            MapeosPorIdentificador[candidato.Identificador] = mapeo;
            _vistos.Add(mapeo.Id);
            CerrarDuplicadoPendiente(candidato, ficha);
            Nuevas++;
        }

        private void CerrarDuplicadoPendiente(CandidatoFuente candidato, FichaBiblioteca ficha)
        {
            if (!ConflictosPendientesPorIdentificador.TryGetValue(candidato.Identificador, out var conflicto) ||
                conflicto.Tipo != TipoConflictoSincronizacion.PosibleDuplicado)
            {
                return;
            }

            var fechaDeteccion = conflicto.FechaDeteccionUtc;
            conflicto.Reasignar(
                TipoConflictoSincronizacion.PosibleDuplicado,
                ficha.Id,
                [],
                candidato.Url,
                candidato.Coleccion,
                candidato.Titulo,
                candidato.Editorial,
                candidato.Numero,
                candidato.Edicion,
                candidato.Codigo is null ? null : new CodigoEan(candidato.Codigo),
                candidato.Huella,
                fechaDeteccion);
            conflicto.MarcarAplicado(_fecha, ProcedenciaTextos.De(AccionConflicto.Vincular));
            ConflictosPendientesPorIdentificador.Remove(candidato.Identificador);
        }

        private List<FichaBiblioteca> BuscarCandidatos(CandidatoFuente candidato)
        {
            return _fichas
                .Where(ficha =>
                {
                    var obra = ObrasPorId[ficha.ObraId];
                    var coleccion = ColeccionesPorId[obra.ColeccionId];
                    return Iguales(ficha.Editorial, candidato.Editorial)
                        && ficha.Numero == candidato.Numero
                        && IgualesOpcional(ficha.Edicion, candidato.Edicion)
                        && Iguales(obra.Titulo, candidato.Titulo)
                        && Iguales(coleccion.Nombre, candidato.Coleccion);
                })
                .ToList();
        }

        private void EvaluarCambios(FichaBiblioteca ficha, CandidatoFuente candidato)
        {
            var obra = ObrasPorId[ficha.ObraId];
            var coleccion = ColeccionesPorId[obra.ColeccionId];
            var tituloCambia = !Iguales(obra.Titulo, candidato.Titulo);
            var coleccionCambia = !Iguales(coleccion.Nombre, candidato.Coleccion);
            var editorialCambia = !Iguales(ficha.Editorial, candidato.Editorial);
            var numeroCambia = candidato.Numero is not null && ficha.Numero != candidato.Numero;
            var edicionCambia = candidato.Edicion is not null && !IgualesOpcional(ficha.Edicion, candidato.Edicion);
            var codigoCambia = candidato.Codigo is not null &&
                !string.Equals(ficha.CodigoEan?.Valor, candidato.Codigo, StringComparison.Ordinal);

            if (!tituloCambia && !coleccionCambia && !editorialCambia &&
                !numeroCambia && !edicionCambia && !codigoCambia)
            {
                return;
            }

            if (CorreccionesPorFicha.TryGetValue(ficha.Id, out var correccion) &&
                ((tituloCambia && correccion.TituloMarcado) ||
                 (coleccionCambia && correccion.ColeccionMarcada) ||
                 (editorialCambia && correccion.EditorialMarcada) ||
                 (numeroCambia && correccion.NumeroMarcado) ||
                 (edicionCambia && correccion.EdicionMarcada) ||
                 (codigoCambia && correccion.CodigoMarcado)))
            {
                CrearOActualizarConflicto(
                    candidato,
                    TipoConflictoSincronizacion.OverrideLocal,
                    ficha.Id,
                    []);
                return;
            }

            if (!editorialCambia && !numeroCambia && !edicionCambia && !codigoCambia &&
                (tituloCambia || coleccionCambia) &&
                IntentarCambioBibliografico(ficha, candidato))
            {
                Actualizadas++;
                return;
            }

            CrearOActualizarConflicto(
                candidato,
                TipoConflictoSincronizacion.CambioPropuesto,
                ficha.Id,
                []);
        }

        private bool IntentarCambioBibliografico(FichaBiblioteca ficha, CandidatoFuente candidato)
        {
            var obraAnterior = ObrasPorId[ficha.ObraId];
            var coleccionAnterior = ColeccionesPorId[obraAnterior.ColeccionId];
            var coleccionDestino = _colecciones.FirstOrDefault(
                coleccion => Iguales(coleccion.Nombre, candidato.Coleccion));
            var obraDestino = coleccionDestino is null
                ? null
                : _obras.FirstOrDefault(obra =>
                    obra.ColeccionId == coleccionDestino.Id && Iguales(obra.Titulo, candidato.Titulo));
            if (obraDestino is not null &&
                _fichas.Any(otra => otra.Id != ficha.Id &&
                    otra.ObraId == obraDestino.Id &&
                    ClaveIgual(otra, ficha.Editorial, ficha.Numero, ficha.Edicion)))
            {
                return false;
            }

            coleccionDestino ??= ObtenerOCrearColeccion(candidato.Coleccion);
            obraDestino ??= ObtenerOCrearObra(coleccionDestino.Id, candidato.Titulo);

            var entrada = _db.Entry(ficha);
            entrada.Property(otra => otra.ObraId).CurrentValue = obraDestino.Id;
            entrada.Property(otra => otra.ObraId).IsModified = true;
            LimpiarObraAnterior(ficha, obraAnterior, coleccionAnterior, obraDestino, coleccionDestino);
            return true;
        }

        private void LimpiarObraAnterior(
            FichaBiblioteca ficha,
            ObraBiblioteca obraAnterior,
            ColeccionBiblioteca coleccionAnterior,
            ObraBiblioteca obraDestino,
            ColeccionBiblioteca coleccionDestino)
        {
            if (obraAnterior.Id == obraDestino.Id)
            {
                return;
            }

            var obraAnteriorEnUso = _fichas.Any(otra => otra.Id != ficha.Id && otra.ObraId == obraAnterior.Id);
            if (obraAnteriorEnUso)
            {
                return;
            }

            _db.ObrasBiblioteca.Remove(obraAnterior);
            _obras.Remove(obraAnterior);
            ObrasPorId.Remove(obraAnterior.Id);
            if (obraAnterior.ColeccionId == coleccionDestino.Id)
            {
                return;
            }

            var coleccionEnUso = _obras.Any(otra => otra.Id != obraAnterior.Id &&
                otra.ColeccionId == obraAnterior.ColeccionId);
            if (coleccionEnUso)
            {
                return;
            }

            _db.ColeccionesBiblioteca.Remove(coleccionAnterior);
            _colecciones.Remove(coleccionAnterior);
            ColeccionesPorId.Remove(coleccionAnterior.Id);
        }

        private ColeccionBiblioteca ObtenerOCrearColeccion(string nombre)
        {
            var existente = _colecciones.FirstOrDefault(coleccion => Iguales(coleccion.Nombre, nombre));
            if (existente is not null)
            {
                return existente;
            }

            var nueva = new ColeccionBiblioteca(Guid.NewGuid(), nombre);
            _db.ColeccionesBiblioteca.Add(nueva);
            _colecciones.Add(nueva);
            ColeccionesPorId[nueva.Id] = nueva;
            return nueva;
        }

        private ObraBiblioteca ObtenerOCrearObra(Guid coleccionId, string titulo)
        {
            var existente = _obras.FirstOrDefault(obra =>
                obra.ColeccionId == coleccionId && Iguales(obra.Titulo, titulo));
            if (existente is not null)
            {
                return existente;
            }

            var nueva = new ObraBiblioteca(Guid.NewGuid(), coleccionId, titulo);
            _db.ObrasBiblioteca.Add(nueva);
            _obras.Add(nueva);
            ObrasPorId[nueva.Id] = nueva;
            return nueva;
        }

        private void CrearOActualizarConflicto(
            CandidatoFuente candidato,
            TipoConflictoSincronizacion tipo,
            Guid? fichaId,
            IReadOnlyCollection<Guid> candidatos)
        {
            if (ConflictosPendientesPorIdentificador.TryGetValue(candidato.Identificador, out var existente))
            {
                existente.Reasignar(
                    tipo,
                    fichaId,
                    candidatos,
                    candidato.Url,
                    candidato.Coleccion,
                    candidato.Titulo,
                    candidato.Editorial,
                    candidato.Numero,
                    candidato.Edicion,
                    candidato.Codigo is null ? null : new CodigoEan(candidato.Codigo),
                    candidato.Huella,
                    _fecha);
                return;
            }

            var conflicto = new ConflictoSincronizacion(
                Guid.NewGuid(),
                _alias,
                candidato.Identificador,
                candidato.Url,
                tipo,
                fichaId,
                candidatos,
                candidato.Coleccion,
                candidato.Titulo,
                candidato.Editorial,
                candidato.Numero,
                candidato.Edicion,
                candidato.Codigo is null ? null : new CodigoEan(candidato.Codigo),
                candidato.Huella,
                _fecha);
            _db.ConflictosSincronizacion.Add(conflicto);
            ConflictosPendientesPorIdentificador[candidato.Identificador] = conflicto;
            ConflictosCreados++;
        }

        private bool TituloYColeccionIguales(
            FichaBiblioteca ficha,
            string titulo,
            string coleccion)
        {
            var obra = ObrasPorId[ficha.ObraId];
            var coleccionActual = ColeccionesPorId[obra.ColeccionId];
            return Iguales(obra.Titulo, titulo) && Iguales(coleccionActual.Nombre, coleccion);
        }

        private static bool ClaveIgual(
            FichaBiblioteca ficha,
            string editorial,
            int? numero,
            string? edicion) =>
            Iguales(ficha.Editorial, editorial)
            && ficha.Numero == numero
            && IgualesOpcional(ficha.Edicion, edicion);
    }
}
