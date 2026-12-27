using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Recupera las filas heredadas de Series y Tomos que quedaron sin ficha al aplicar
/// las migraciones de Biblioteca y AsociacionesCuenta: crea la colección, las obras y
/// las fichas que faltan, enlaza cada Tomo, limpia los datos heredados y deja una
/// asociación con la cuenta marcador y «Tengo» para que el arranque la reclame.
/// Es idempotente: los tomos ya enlazados no se vuelven a procesar y una asociación
/// existente o borrada por la cuenta no se recrea.
/// </summary>
public static class RecuperacionDeColeccionHeredada
{
    public const string NombreColeccion = "Colección migrada";

    public static async Task<int> RecuperarAsync(
        ComictecaDbContext db,
        CancellationToken cancellationToken = default)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var tomos = await db.Tomos.ToListAsync(cancellationToken);
        var pendientes = tomos
            .Where(tomo => tomo.FichaBibliotecaId is null)
            .ToList();
        if (pendientes.Count == 0)
        {
            await transaccion.RollbackAsync(cancellationToken);
            return 0;
        }

        var series = await db.Series.AsNoTracking().ToDictionaryAsync(
            serie => serie.Id,
            cancellationToken);
        var colecciones = await db.ColeccionesBiblioteca.ToListAsync(cancellationToken);
        var obras = await db.ObrasBiblioteca.ToListAsync(cancellationToken);
        var fichas = await db.FichasBiblioteca.ToListAsync(cancellationToken);

        var fichasEnlazadas = tomos
            .Where(tomo => tomo.FichaBibliotecaId is not null)
            .Select(tomo => tomo.FichaBibliotecaId!.Value)
            .ToHashSet();
        var fichasConAsociacion = (await db.AsociacionesCuenta.AsNoTracking()
                .Select(asociacion => asociacion.FichaBibliotecaId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var obrasPorId = obras.ToDictionary(obra => obra.Id);
        var fichasPorCodigo = new Dictionary<string, FichaBiblioteca>(StringComparer.Ordinal);
        var fichasPorClave = new Dictionary<ClaveFicha, List<FichaBiblioteca>>();
        var fichasPorObra = new Dictionary<ClaveFichaEnObra, FichaBiblioteca>();
        foreach (var ficha in fichas)
        {
            if (ficha.CodigoEan is not null)
            {
                fichasPorCodigo[ficha.CodigoEan.Valor] = ficha;
            }

            if (obrasPorId.TryGetValue(ficha.ObraId, out var obraDeFicha))
            {
                var clave = ClaveFicha.De(obraDeFicha.Titulo, ficha);
                if (!fichasPorClave.TryGetValue(clave, out var candidatas))
                {
                    fichasPorClave[clave] = candidatas = [];
                }

                candidatas.Add(ficha);
                fichasPorObra[ClaveFichaEnObra.De(ficha)] = ficha;
            }
        }

        var obrasPorClave = new Dictionary<ClaveObra, ObraBiblioteca>();
        foreach (var obra in obras)
        {
            obrasPorClave.TryAdd(new ClaveObra(obra.ColeccionId, Norm(obra.Titulo)), obra);
        }

        ColeccionBiblioteca? coleccion = colecciones.FirstOrDefault(
            candidata => string.Equals(
                candidata.Nombre.Trim(),
                NombreColeccion,
                StringComparison.OrdinalIgnoreCase));

        var ordenados = pendientes
            .Where(tomo => series.ContainsKey(tomo.SerieId))
            .OrderBy(tomo => series[tomo.SerieId].Titulo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(tomo => series[tomo.SerieId].Editorial, StringComparer.OrdinalIgnoreCase)
            .ThenBy(tomo => tomo.NumeroHeredado)
            .ThenBy(tomo => tomo.Id);

        var recuperados = 0;
        foreach (var tomo in ordenados)
        {
            var serie = series[tomo.SerieId];
            var titulo = serie.Titulo.Trim();
            var editorial = serie.Editorial.Trim();
            var edicion = string.IsNullOrWhiteSpace(tomo.EdicionHeredada)
                ? null
                : tomo.EdicionHeredada.Trim();
            if (titulo.Length == 0
                || titulo.Length > ObraBiblioteca.TituloMaximo
                || editorial.Length == 0
                || editorial.Length > FichaBiblioteca.EditorialMaxima
                || edicion is not null && edicion.Length > FichaBiblioteca.EdicionMaxima)
            {
                // Una fila heredada inconsistente no puede tumbar el arranque: se
                // deja intacta para revisarla más adelante y se sigue con el resto.
                continue;
            }

            var numero = tomo.NumeroHeredado is > 0 ? tomo.NumeroHeredado : null;

            FichaBiblioteca? ficha = null;
            var codigo = tomo.Codigo?.Valor;
            if (codigo is not null)
            {
                fichasPorCodigo.TryGetValue(codigo, out ficha);
            }

            var claveFicha = new ClaveFicha(Norm(titulo), Norm(editorial), numero, Norm(edicion));
            if (ficha is null
                && fichasPorClave.TryGetValue(claveFicha, out var candidatas)
                && candidatas.Count == 1)
            {
                ficha = candidatas[0];
            }

            if (ficha is null)
            {
                if (coleccion is null)
                {
                    coleccion = new ColeccionBiblioteca(Guid.NewGuid(), NombreColeccion);
                    db.ColeccionesBiblioteca.Add(coleccion);
                }

                var claveObra = new ClaveObra(coleccion.Id, Norm(titulo));
                if (!obrasPorClave.TryGetValue(claveObra, out var obra))
                {
                    obra = new ObraBiblioteca(Guid.NewGuid(), coleccion.Id, titulo);
                    db.ObrasBiblioteca.Add(obra);
                    obrasPorClave[claveObra] = obra;
                }

                var claveEnObra = new ClaveFichaEnObra(
                    obra.Id,
                    Norm(editorial),
                    numero,
                    Norm(edicion));
                if (!fichasPorObra.TryGetValue(claveEnObra, out ficha))
                {
                    ficha = new FichaBiblioteca(
                        Guid.NewGuid(),
                        obra.Id,
                        editorial,
                        numero,
                        edicion,
                        tomo.Codigo);
                    db.FichasBiblioteca.Add(ficha);
                    fichasPorObra[claveEnObra] = ficha;
                    if (!fichasPorClave.TryGetValue(claveFicha, out var lista))
                    {
                        fichasPorClave[claveFicha] = lista = [];
                    }

                    lista.Add(ficha);
                    if (codigo is not null)
                    {
                        fichasPorCodigo[codigo] = ficha;
                    }
                }
            }

            if (codigo is not null && ficha.CodigoEan is null)
            {
                AsignarCodigo(db, ficha, tomo.Codigo!, fichasPorCodigo);
            }

            if (!fichasEnlazadas.Add(ficha.Id))
            {
                // Hay dos filas heredadas para la misma ficha: el índice único de
                // Tomos.FichaBibliotecaId solo admite un enlace y la posesión es una.
                db.Tomos.Remove(tomo);
                continue;
            }

            var entrada = db.Entry(tomo);
            entrada.Property(candidato => candidato.FichaBibliotecaId).CurrentValue = ficha.Id;
            entrada.Property(candidato => candidato.FichaBibliotecaId).IsModified = true;
            entrada.Property(candidato => candidato.NumeroHeredado).CurrentValue = null;
            entrada.Property(candidato => candidato.NumeroHeredado).IsModified = true;
            entrada.Property(candidato => candidato.EdicionHeredada).CurrentValue = null;
            entrada.Property(candidato => candidato.EdicionHeredada).IsModified = true;

            if (fichasConAsociacion.Add(ficha.Id))
            {
                db.AsociacionesCuenta.Add(new AsociacionCuenta(
                    Guid.NewGuid(),
                    AsociacionCuenta.CuentaDeMigracion,
                    ficha.Id,
                    tengo: true,
                    leido: false));
            }

            recuperados++;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaccion.CommitAsync(cancellationToken);
        return recuperados;
    }

    private static void AsignarCodigo(
        ComictecaDbContext db,
        FichaBiblioteca ficha,
        CodigoEan codigo,
        Dictionary<string, FichaBiblioteca> fichasPorCodigo)
    {
        var entrada = db.Entry(ficha);
        entrada.Property(candidata => candidata.CodigoEan).CurrentValue = codigo;
        entrada.Property(candidata => candidata.CodigoEan).IsModified = true;
        fichasPorCodigo[codigo.Valor] = ficha;
    }

    private static string Norm(string? valor) =>
        (valor ?? string.Empty).Trim().ToUpperInvariant();

    private readonly record struct ClaveFicha(string Titulo, string Editorial, int? Numero, string Edicion)
    {
        public static ClaveFicha De(string titulo, FichaBiblioteca ficha) =>
            new(Norm(titulo), Norm(ficha.Editorial), ficha.Numero, Norm(ficha.Edicion));
    }

    private readonly record struct ClaveFichaEnObra(Guid ObraId, string Editorial, int? Numero, string Edicion)
    {
        public static ClaveFichaEnObra De(FichaBiblioteca ficha) =>
            new(ficha.ObraId, Norm(ficha.Editorial), ficha.Numero, Norm(ficha.Edicion));
    }

    private readonly record struct ClaveObra(Guid ColeccionId, string Titulo);
}
