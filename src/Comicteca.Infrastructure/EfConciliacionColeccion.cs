using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Concilia la colección heredada y las filas del CSV con la Biblioteca sobre EF Core,
/// dentro de una única transacción. Resuelve primero por EAN/ISBN y después por título,
/// editorial y número; una coincidencia ambigua no se confirma. Nunca crea ni modifica
/// fichas de Biblioteca y mueve las filas no resueltas a la cuarentena sin duplicarlas.
/// </summary>
public sealed class EfConciliacionColeccion(
    ComictecaDbContext db,
    IIdentidadDeLaEscritura? identidad = null) : IConciliacionColeccion
{
    public async Task<ResultadoConciliacion> ConciliarAsync(
        IReadOnlyList<FilaConciliacion> filasCsv,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filasCsv);

        var validacion = ValidadorConciliacion.Validar(filasCsv);
        if (!validacion.EsValida)
        {
            return ResultadoConciliacion.Rechazada(validacion.Errores);
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var series = await db.Series.ToListAsync(cancellationToken);
            var seriesPorId = series.ToDictionary(serie => serie.Id);
            var tomos = await db.Tomos.ToListAsync(cancellationToken);
            var cuarentena = await db.Cuarentena.ToListAsync(cancellationToken);
            var indice = await CargarIndiceAsync(cancellationToken);

            var cuenta = string.IsNullOrWhiteSpace(identidad?.Cuenta) ? null : identidad!.Cuenta!.Trim();
            var asociaciones = cuenta is null
                ? []
                : await db.AsociacionesCuenta
                    .Where(asociacion => asociacion.CuentaId == cuenta)
                    .ToListAsync(cancellationToken);
            var asociacionesPorFicha = asociaciones.ToDictionary(asociacion => asociacion.FichaBibliotecaId);

            void AsegurarAsociacion(Guid fichaId)
            {
                if (cuenta is null)
                {
                    return;
                }

                if (asociacionesPorFicha.TryGetValue(fichaId, out var existente))
                {
                    if (!existente.Tengo)
                    {
                        existente.Actualizar(true, existente.Leido);
                    }

                    return;
                }

                var nueva = new AsociacionCuenta(
                    Guid.NewGuid(),
                    cuenta,
                    fichaId,
                    tengo: true,
                    leido: false);
                db.AsociacionesCuenta.Add(nueva);
                asociacionesPorFicha[fichaId] = nueva;
            }

            var cuarentenaPorClave = new Dictionary<ClaveCuarentena, FilaEnCuarentena>();
            foreach (var fila in cuarentena)
            {
                cuarentenaPorClave.TryAdd(
                    ClaveCuarentenaDe(fila.Serie, fila.Editorial, fila.Numero, fila.Edicion, fila.Codigo?.Valor),
                    fila);
            }

            var clavesCuarentena = cuarentenaPorClave.Keys.ToHashSet();
            var cuarentenaTotal = cuarentena.Count;

            var fichasEnlazadas = tomos
                .Where(tomo => tomo.FichaBibliotecaId is not null)
                .Select(tomo => tomo.FichaBibliotecaId!.Value)
                .ToHashSet();
            var codigosUsados = tomos
                .Where(tomo => tomo.Codigo is not null)
                .Select(tomo => tomo.Codigo!.Valor)
                .ToHashSet(StringComparer.Ordinal);
            var seriesPorClave = new Dictionary<ClaveSerie, Serie>();
            foreach (var serie in series)
            {
                seriesPorClave.TryAdd(ClaveSerieDe(serie.Titulo, serie.Editorial), serie);
            }

            var tomosPorSerie = tomos
                .GroupBy(tomo => tomo.SerieId)
                .ToDictionary(grupo => grupo.Key, grupo => grupo.Count());
            var seriesConHeredadosRetirados = new HashSet<Guid>();

            var heredados = tomos
                .Where(tomo => tomo.FichaBibliotecaId is null)
                .OrderBy(tomo => seriesPorId[tomo.SerieId].Titulo, StringComparer.OrdinalIgnoreCase)
                .ThenBy(tomo => seriesPorId[tomo.SerieId].Editorial, StringComparer.OrdinalIgnoreCase)
                .ThenBy(tomo => tomo.NumeroHeredado)
                .ThenBy(tomo => tomo.Id)
                .ToList();

            var confirmadas = 0;
            var enlazadas = 0;
            var yaEnlazadas = 0;
            var sinConciliar = 0;
            var nuevasEnCuarentena = 0;
            var cuarentenaYaExistente = 0;

            void RetirarDeCuarentena(
                string serie,
                string editorial,
                int? numero,
                string? edicion,
                string? codigo)
            {
                var clave = ClaveCuarentenaDe(serie, editorial, numero, edicion, codigo);
                if (!clavesCuarentena.Remove(clave) || !cuarentenaPorClave.Remove(clave, out var fila))
                {
                    return;
                }

                var entrada = db.Entry(fila);
                if (entrada.State == EntityState.Added)
                {
                    entrada.State = EntityState.Detached;
                    nuevasEnCuarentena--;
                }
                else
                {
                    db.Cuarentena.Remove(fila);
                }

                cuarentenaTotal = Math.Max(0, cuarentenaTotal - 1);
            }

            void AnadirACuarentena(
                string serie,
                string editorial,
                int? numero,
                string? edicion,
                string? codigo)
            {
                var clave = ClaveCuarentenaDe(serie, editorial, numero, edicion, codigo);
                if (!clavesCuarentena.Add(clave))
                {
                    cuarentenaYaExistente++;
                    return;
                }

                var fila = new FilaEnCuarentena(
                    Guid.NewGuid(),
                    serie,
                    editorial,
                    numero,
                    edicion,
                    codigo is null ? null : new CodigoEan(codigo));
                db.Cuarentena.Add(fila);
                cuarentenaPorClave[clave] = fila;
                nuevasEnCuarentena++;
                cuarentenaTotal++;
            }

            foreach (var tomo in heredados)
            {
                var serie = seriesPorId[tomo.SerieId];
                var codigoAnterior = tomo.Codigo?.Valor;
                if (codigoAnterior is not null)
                {
                    codigosUsados.Remove(codigoAnterior);
                }

                var ficha = Resolver(indice, serie.Titulo, serie.Editorial, tomo.NumeroHeredado, codigoAnterior);
                var puedeEnlazar = ficha is not null
                    && !fichasEnlazadas.Contains(ficha.Id)
                    && (ficha.CodigoEan is null || !codigosUsados.Contains(ficha.CodigoEan.Valor));

                if (puedeEnlazar)
                {
                    RetirarDeCuarentena(
                        serie.Titulo,
                        serie.Editorial,
                        tomo.NumeroHeredado,
                        tomo.EdicionHeredada,
                        codigoAnterior);
                    var entrada = db.Entry(tomo);
                    entrada.Property(candidato => candidato.FichaBibliotecaId).CurrentValue = ficha!.Id;
                    entrada.Property(candidato => candidato.FichaBibliotecaId).IsModified = true;
                    entrada.Property(candidato => candidato.Codigo).CurrentValue = ficha.CodigoEan;
                    entrada.Property(candidato => candidato.Codigo).IsModified = true;
                    entrada.Property(candidato => candidato.NumeroHeredado).CurrentValue = null;
                    entrada.Property(candidato => candidato.NumeroHeredado).IsModified = true;
                    entrada.Property(candidato => candidato.EdicionHeredada).CurrentValue = null;
                    entrada.Property(candidato => candidato.EdicionHeredada).IsModified = true;

                    fichasEnlazadas.Add(ficha.Id);
                    if (ficha.CodigoEan is not null)
                    {
                        codigosUsados.Add(ficha.CodigoEan.Valor);
                    }

                    AsegurarAsociacion(ficha.Id);
                    confirmadas++;
                    enlazadas++;
                }
                else
                {
                    db.Tomos.Remove(tomo);
                    DecrementarTomoDeSerie(tomosPorSerie, tomo.SerieId);
                    seriesConHeredadosRetirados.Add(tomo.SerieId);
                    AnadirACuarentena(
                        serie.Titulo,
                        serie.Editorial,
                        tomo.NumeroHeredado,
                        tomo.EdicionHeredada,
                        codigoAnterior);
                    sinConciliar++;
                }
            }

            foreach (var fila in validacion.Filas)
            {
                var ficha = Resolver(indice, fila.Serie, fila.Editorial, fila.Numero, fila.Codigo);
                if (ficha is null)
                {
                    AnadirACuarentena(fila.Serie, fila.Editorial, fila.Numero, fila.Edicion, fila.Codigo);
                    sinConciliar++;
                    continue;
                }

                if (fichasEnlazadas.Contains(ficha.Id))
                {
                    RetirarDeCuarentena(fila.Serie, fila.Editorial, fila.Numero, fila.Edicion, fila.Codigo);
                    AsegurarAsociacion(ficha.Id);
                    confirmadas++;
                    yaEnlazadas++;
                    continue;
                }

                if (ficha.CodigoEan is not null && codigosUsados.Contains(ficha.CodigoEan.Valor))
                {
                    AnadirACuarentena(fila.Serie, fila.Editorial, fila.Numero, fila.Edicion, fila.Codigo);
                    sinConciliar++;
                    continue;
                }

                RetirarDeCuarentena(fila.Serie, fila.Editorial, fila.Numero, fila.Edicion, fila.Codigo);
                var claveSerie = ClaveSerieDe(fila.Serie, fila.Editorial);
                if (!seriesPorClave.TryGetValue(claveSerie, out var serie))
                {
                    serie = new Serie(Guid.NewGuid(), fila.Serie, fila.Editorial);
                    db.Series.Add(serie);
                    seriesPorId[serie.Id] = serie;
                    seriesPorClave[claveSerie] = serie;
                    tomosPorSerie[serie.Id] = 0;
                }

                db.Tomos.Add(new Tomo(Guid.NewGuid(), serie.Id, ficha.Id, ficha.CodigoEan));
                tomosPorSerie[serie.Id] = tomosPorSerie.GetValueOrDefault(serie.Id) + 1;
                fichasEnlazadas.Add(ficha.Id);
                if (ficha.CodigoEan is not null)
                {
                    codigosUsados.Add(ficha.CodigoEan.Valor);
                }

                AsegurarAsociacion(ficha.Id);
                confirmadas++;
                enlazadas++;
            }

            foreach (var serieId in seriesConHeredadosRetirados)
            {
                if (tomosPorSerie.GetValueOrDefault(serieId) == 0
                    && seriesPorId.TryGetValue(serieId, out var serie))
                {
                    db.Series.Remove(serie);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);

            return new ResultadoConciliacion(
                true,
                heredados.Count + validacion.Filas.Count,
                confirmadas,
                enlazadas,
                yaEnlazadas,
                sinConciliar,
                nuevasEnCuarentena,
                cuarentenaYaExistente,
                cuarentenaTotal,
                []);
        }
        catch (DbUpdateException)
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return ResultadoConciliacion.Rechazada(
            [
                new ErrorConciliacion(
                    0,
                    "Conciliacion",
                    "No se pudo guardar la conciliación completa; no se aplicó ningún cambio.")
            ]);
        }
    }

    private async Task<IndiceDeFichas> CargarIndiceAsync(CancellationToken cancellationToken)
    {
        var filas = await (
                from ficha in db.FichasBiblioteca.AsNoTracking()
                join obra in db.ObrasBiblioteca.AsNoTracking() on ficha.ObraId equals obra.Id
                select new { Ficha = ficha, Titulo = obra.Titulo })
            .ToListAsync(cancellationToken);

        var porCodigo = new Dictionary<string, FichaResoluble>(StringComparer.Ordinal);
        var porClave = new Dictionary<ClaveFicha, List<FichaResoluble>>();

        foreach (var fila in filas)
        {
            var ficha = new FichaResoluble(
                fila.Ficha.Id,
                fila.Titulo,
                fila.Ficha.Editorial,
                fila.Ficha.Numero,
                fila.Ficha.Edicion,
                fila.Ficha.CodigoEan);

            if (ficha.CodigoEan is not null)
            {
                porCodigo.TryAdd(ficha.CodigoEan.Valor, ficha);
            }

            var clave = ClaveFichaDe(ficha.Titulo, ficha.Editorial, ficha.Numero);
            if (!porClave.TryGetValue(clave, out var candidatas))
            {
                porClave[clave] = candidatas = [];
            }

            candidatas.Add(ficha);
        }

        return new IndiceDeFichas(porCodigo, porClave);
    }

    private static FichaResoluble? Resolver(
        IndiceDeFichas indice,
        string titulo,
        string editorial,
        int? numero,
        string? codigo)
    {
        if (codigo is not null && indice.PorCodigo.TryGetValue(codigo, out var porCodigo))
        {
            return porCodigo;
        }

        var clave = ClaveFichaDe(titulo, editorial, numero);
        return indice.PorClave.TryGetValue(clave, out var candidatas) && candidatas.Count == 1
            ? candidatas[0]
            : null;
    }

    private static void DecrementarTomoDeSerie(Dictionary<Guid, int> tomosPorSerie, Guid serieId)
    {
        var restantes = tomosPorSerie.GetValueOrDefault(serieId) - 1;
        tomosPorSerie[serieId] = Math.Max(0, restantes);
    }

    private static ClaveFicha ClaveFichaDe(string titulo, string editorial, int? numero) =>
        new(NormalizarTexto(titulo), NormalizarTexto(editorial), numero);

    private static ClaveSerie ClaveSerieDe(string titulo, string editorial) =>
        new(NormalizarTexto(titulo), NormalizarTexto(editorial));

    private static ClaveCuarentena ClaveCuarentenaDe(
        string serie,
        string editorial,
        int? numero,
        string? edicion,
        string? codigo) =>
        new(
            NormalizarTexto(serie),
            NormalizarTexto(editorial),
            numero,
            edicion is null ? string.Empty : NormalizarTexto(edicion),
            codigo is null ? string.Empty : NormalizarTexto(codigo));

    private static string NormalizarTexto(string valor) => valor.Trim().ToUpperInvariant();

    private sealed record FichaResoluble(
        Guid Id,
        string Titulo,
        string Editorial,
        int? Numero,
        string? Edicion,
        CodigoEan? CodigoEan);

    private sealed record IndiceDeFichas(
        Dictionary<string, FichaResoluble> PorCodigo,
        Dictionary<ClaveFicha, List<FichaResoluble>> PorClave);

    private readonly record struct ClaveFicha(string Titulo, string Editorial, int? Numero);

    private readonly record struct ClaveSerie(string Titulo, string Editorial);

    private readonly record struct ClaveCuarentena(
        string Serie,
        string Editorial,
        int? Numero,
        string Edicion,
        string Codigo);
}
