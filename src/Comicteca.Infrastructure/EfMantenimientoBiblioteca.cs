using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

/// <summary>
/// Mantenimiento de la Biblioteca sobre EF Core. Valida con
/// <see cref="ValidadorImportacionBiblioteca"/> dentro de una transacción y solo guarda si
/// todas las filas son válidas; cualquier error deja la base intacta.
/// </summary>
public sealed class EfMantenimientoBiblioteca(ComictecaDbContext db) : IMantenimientoBiblioteca
{
    public async Task<ResultadoImportacionBiblioteca> ImportarCsvAsync(
        string contenidoCsv,
        CancellationToken cancellationToken = default)
    {
        var lectura = LectorCsvBiblioteca.Leer(contenidoCsv);
        if (lectura.Errores.Count > 0)
        {
            return ResultadoImportacionBiblioteca.Rechazada(lectura.Errores);
        }

        return await ImportarAsync(lectura.Filas, cancellationToken);
    }

    public async Task<ResultadoImportacionBiblioteca> ImportarAsync(
        IReadOnlyList<FilaImportacionBiblioteca> filas,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filas);

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var colecciones = await db.ColeccionesBiblioteca.ToListAsync(cancellationToken);
        var obras = await db.ObrasBiblioteca.ToListAsync(cancellationToken);
        var fichas = await db.FichasBiblioteca.ToListAsync(cancellationToken);
        var tomos = await db.Tomos.AsNoTracking().ToListAsync(cancellationToken);
        var correcciones = await db.CorreccionesLocales.ToDictionaryAsync(
            correccion => correccion.FichaBibliotecaId,
            cancellationToken);

        var estado = new EstadoBibliotecaImportacion(
            colecciones
                .Select(coleccion => new ColeccionEnBiblioteca(coleccion.Id, coleccion.Nombre))
                .ToList(),
            obras
                .Select(obra => new ObraEnBiblioteca(obra.Id, obra.ColeccionId, obra.Titulo))
                .ToList(),
            fichas
                .Select(ficha => new FichaEnBiblioteca(
                    ficha.Id,
                    ficha.ObraId,
                    ficha.Editorial,
                    ficha.Numero,
                    ficha.Edicion,
                    ficha.CodigoEan?.Valor))
                .ToList(),
            tomos
                .Select(tomo => new TomoEnBiblioteca(tomo.Id, tomo.FichaBibliotecaId, tomo.Codigo?.Valor))
                .ToList());

        var validacion = ValidadorImportacionBiblioteca.Validar(filas, estado);
        if (!validacion.EsValida || validacion.Plan is null)
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoImportacionBiblioteca.Rechazada(validacion.Errores);
        }

        var plan = validacion.Plan;
        var fichasPorId = fichas.ToDictionary(ficha => ficha.Id);
        var titulosObra = obras.ToDictionary(obra => obra.Id, obra => obra.Titulo);
        var coleccionDeObra = obras.ToDictionary(obra => obra.Id, obra => obra.ColeccionId);
        var nombresColeccion = colecciones.ToDictionary(coleccion => coleccion.Id, coleccion => coleccion.Nombre);
        foreach (var obra in plan.ObrasNuevas)
        {
            titulosObra[obra.Id] = obra.Titulo;
            coleccionDeObra[obra.Id] = obra.ColeccionId;
        }

        foreach (var coleccion in plan.ColeccionesNuevas)
        {
            nombresColeccion[coleccion.Id] = coleccion.Nombre;
        }

        try
        {
            foreach (var coleccion in plan.ColeccionesNuevas)
            {
                db.ColeccionesBiblioteca.Add(new ColeccionBiblioteca(coleccion.Id, coleccion.Nombre));
            }

            foreach (var obra in plan.ObrasNuevas)
            {
                db.ObrasBiblioteca.Add(new ObraBiblioteca(obra.Id, obra.ColeccionId, obra.Titulo));
            }

            foreach (var ficha in plan.FichasNuevas)
            {
                db.FichasBiblioteca.Add(new FichaBiblioteca(
                    ficha.Id,
                    ficha.ObraId,
                    ficha.Editorial,
                    ficha.Numero,
                    ficha.Edicion,
                    ficha.CodigoEan is null ? null : new CodigoEan(ficha.CodigoEan)));
                var correccionLocal = new CorreccionLocal(Guid.NewGuid(), ficha.Id);
                correccionLocal.Marcar(
                    titulosObra.GetValueOrDefault(ficha.ObraId),
                    nombresColeccion.GetValueOrDefault(coleccionDeObra.GetValueOrDefault(ficha.ObraId)),
                    ficha.Editorial,
                    ficha.Numero,
                    ficha.Edicion,
                    ficha.CodigoEan is null ? null : new CodigoEan(ficha.CodigoEan));
                db.CorreccionesLocales.Add(correccionLocal);
            }

            if (plan.FichasCorregidas.Count > 0)
            {
                var idsCorregidos = plan.FichasCorregidas.Select(correccion => correccion.Id).ToHashSet();
                var tomosEnlazados = await db.Tomos
                    .Where(tomo => tomo.FichaBibliotecaId.HasValue && idsCorregidos.Contains(tomo.FichaBibliotecaId.Value))
                    .ToListAsync(cancellationToken);

                foreach (var correccion in plan.FichasCorregidas)
                {
                    if (!fichasPorId.TryGetValue(correccion.Id, out var ficha))
                    {
                        await transaccion.RollbackAsync(CancellationToken.None);
                        return ResultadoImportacionBiblioteca.Rechazada(
                        [
                            new ErrorImportacionBiblioteca(
                                0,
                                "Importación",
                                "La ficha a corregir ya no existe en la biblioteca.")
                        ]);
                    }

                    var codigo = correccion.CodigoEan is null ? null : new CodigoEan(correccion.CodigoEan);
                    var entrada = db.Entry(ficha);

                    entrada.Property(otra => otra.ObraId).CurrentValue = correccion.ObraId;
                    entrada.Property(otra => otra.ObraId).IsModified = true;
                    entrada.Property(otra => otra.Editorial).CurrentValue = correccion.Editorial;
                    entrada.Property(otra => otra.Editorial).IsModified = true;
                    entrada.Property(otra => otra.Numero).CurrentValue = correccion.Numero;
                    entrada.Property(otra => otra.Numero).IsModified = true;
                    entrada.Property(otra => otra.Edicion).CurrentValue = correccion.Edicion;
                    entrada.Property(otra => otra.Edicion).IsModified = true;
                    entrada.Property(otra => otra.CodigoEan).CurrentValue = codigo;
                    entrada.Property(otra => otra.CodigoEan).IsModified = true;

                    if (!correcciones.TryGetValue(ficha.Id, out var correccionLocal))
                    {
                        correccionLocal = new CorreccionLocal(Guid.NewGuid(), ficha.Id);
                        correcciones[ficha.Id] = correccionLocal;
                        db.CorreccionesLocales.Add(correccionLocal);
                    }

                    correccionLocal.Marcar(
                        titulosObra.GetValueOrDefault(correccion.ObraId),
                        nombresColeccion.GetValueOrDefault(coleccionDeObra.GetValueOrDefault(correccion.ObraId)),
                        correccion.Editorial,
                        correccion.Numero,
                        correccion.Edicion,
                        codigo);

                    foreach (var tomo in tomosEnlazados.Where(tomo => tomo.FichaBibliotecaId == correccion.Id))
                    {
                        var entradaTomo = db.Entry(tomo);
                        entradaTomo.Property(otro => otro.Codigo).CurrentValue = codigo;
                        entradaTomo.Property(otro => otro.Codigo).IsModified = true;
                    }
                }
            }

            if (plan.ObrasEliminadas.Count > 0 || plan.ColeccionesEliminadas.Count > 0)
            {
                var obrasEliminadas = plan.ObrasEliminadas.ToHashSet();
                foreach (var obra in obras.Where(obra => obrasEliminadas.Contains(obra.Id)))
                {
                    db.ObrasBiblioteca.Remove(obra);
                }

                var coleccionesEliminadas = plan.ColeccionesEliminadas.ToHashSet();
                foreach (var coleccion in colecciones.Where(coleccion => coleccionesEliminadas.Contains(coleccion.Id)))
                {
                    db.ColeccionesBiblioteca.Remove(coleccion);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return ResultadoImportacionBiblioteca.Rechazada(
            [
                new ErrorImportacionBiblioteca(
                    0,
                    "Importación",
                    "No se pudo guardar la importación completa; no se aplicó ningún cambio.")
            ]);
        }

        return new ResultadoImportacionBiblioteca(
            true,
            plan.FichasNuevas.Count,
            plan.FichasCorregidas.Count,
            []);
    }

    public async Task<ResultadoFichaBiblioteca> CrearFichaAsync(
        EntradaFichaBiblioteca entrada,
        CancellationToken cancellationToken = default)
    {
        var (datos, errores) = ValidarEntrada(entrada);
        if (datos is null)
        {
            return ResultadoFichaBiblioteca.Invalida(errores);
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var colecciones = await db.ColeccionesBiblioteca.ToListAsync(cancellationToken);
        var obras = await db.ObrasBiblioteca.ToListAsync(cancellationToken);
        var fichas = await db.FichasBiblioteca.ToListAsync(cancellationToken);

        if (datos.CodigoEan is not null &&
            fichas.Any(ficha => ficha.CodigoEan?.Valor == datos.CodigoEan))
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoFichaBiblioteca.Conflicto(
                "codigoEan",
                "Ya existe una ficha con ese código EAN en la Biblioteca.");
        }

        var (coleccion, coleccionNueva) = ResolverColeccion(colecciones, datos.Coleccion);
        var (obra, obraNueva) = ResolverObra(obras, coleccion.Id, datos.Titulo);

        if (fichas.Any(ficha =>
                ficha.ObraId == obra.Id
                && ClaveFichaIgual(ficha, datos)))
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoFichaBiblioteca.Conflicto(
                "ficha",
                "Ya existe una ficha con la misma obra, editorial, número y edición en la Biblioteca.");
        }

        var nueva = new FichaBiblioteca(
            Guid.NewGuid(),
            obra.Id,
            datos.Editorial,
            datos.Numero,
            datos.Edicion,
            datos.CodigoEan is null ? null : new CodigoEan(datos.CodigoEan));

        try
        {
            if (coleccionNueva)
            {
                db.ColeccionesBiblioteca.Add(coleccion);
            }

            if (obraNueva)
            {
                db.ObrasBiblioteca.Add(obra);
            }

            db.FichasBiblioteca.Add(nueva);
            var correccionLocal = new CorreccionLocal(Guid.NewGuid(), nueva.Id);
            correccionLocal.Marcar(
                titulo: obra.Titulo,
                coleccion: coleccion.Nombre,
                editorial: datos.Editorial,
                numero: datos.Numero,
                edicion: datos.Edicion,
                codigoEan: datos.CodigoEan is null ? null : new CodigoEan(datos.CodigoEan));
            db.CorreccionesLocales.Add(correccionLocal);
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return ResultadoFichaBiblioteca.Conflicto(
                "ficha",
                "Ya existe una ficha con la misma identidad o código EAN en la Biblioteca.");
        }

        return ResultadoFichaBiblioteca.Guardada(ADto(nueva, obra, coleccion));
    }

    public async Task<ResultadoFichaBiblioteca> ActualizarFichaAsync(
        Guid id,
        EntradaFichaBiblioteca entrada,
        CancellationToken cancellationToken = default)
    {
        var (datos, errores) = ValidarEntrada(entrada);
        if (datos is null)
        {
            return ResultadoFichaBiblioteca.Invalida(errores);
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var ficha = await db.FichasBiblioteca.SingleOrDefaultAsync(otra => otra.Id == id, cancellationToken);
        if (ficha is null)
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoFichaBiblioteca.NoEncontrada("La ficha no existe en la Biblioteca.");
        }

        var colecciones = await db.ColeccionesBiblioteca.ToListAsync(cancellationToken);
        var obras = await db.ObrasBiblioteca.ToListAsync(cancellationToken);
        var fichas = await db.FichasBiblioteca.ToListAsync(cancellationToken);
        var tomos = await db.Tomos.ToListAsync(cancellationToken);
        var correccionLocal = await db.CorreccionesLocales
            .SingleOrDefaultAsync(correccion => correccion.FichaBibliotecaId == id, cancellationToken);

        if (datos.CodigoEan is not null &&
            fichas.Any(otra => otra.Id != id && otra.CodigoEan?.Valor == datos.CodigoEan))
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoFichaBiblioteca.Conflicto(
                "codigoEan",
                "Ya existe otra ficha con ese código EAN en la Biblioteca.");
        }

        var (coleccion, coleccionNueva) = ResolverColeccion(colecciones, datos.Coleccion);
        var (obra, obraNueva) = ResolverObra(obras, coleccion.Id, datos.Titulo);

        if (fichas.Any(otra => otra.Id != id
                && otra.ObraId == obra.Id
                && ClaveFichaIgual(otra, datos)))
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoFichaBiblioteca.Conflicto(
                "ficha",
                "Ya existe otra ficha con la misma obra, editorial, número y edición en la Biblioteca.");
        }

        var codigo = datos.CodigoEan is null ? null : new CodigoEan(datos.CodigoEan);
        if (codigo is not null &&
            tomos.Any(tomo => tomo.FichaBibliotecaId != id && tomo.Codigo?.Valor == codigo.Valor))
        {
            await transaccion.RollbackAsync(cancellationToken);
            return ResultadoFichaBiblioteca.Conflicto(
                "codigoEan",
                "El código EAN ya está vinculado a otro tomo de la colección.");
        }

        var obraAnteriorId = ficha.ObraId;
        var obraAnterior = obras.SingleOrDefault(otra => otra.Id == obraAnteriorId);

        try
        {
            if (coleccionNueva)
            {
                db.ColeccionesBiblioteca.Add(coleccion);
            }

            if (obraNueva)
            {
                db.ObrasBiblioteca.Add(obra);
            }

            var entradaFicha = db.Entry(ficha);
            entradaFicha.Property(otra => otra.ObraId).CurrentValue = obra.Id;
            entradaFicha.Property(otra => otra.ObraId).IsModified = true;
            entradaFicha.Property(otra => otra.Editorial).CurrentValue = datos.Editorial;
            entradaFicha.Property(otra => otra.Editorial).IsModified = true;
            entradaFicha.Property(otra => otra.Numero).CurrentValue = datos.Numero;
            entradaFicha.Property(otra => otra.Numero).IsModified = true;
            entradaFicha.Property(otra => otra.Edicion).CurrentValue = datos.Edicion;
            entradaFicha.Property(otra => otra.Edicion).IsModified = true;
            entradaFicha.Property(otra => otra.CodigoEan).CurrentValue = codigo;
            entradaFicha.Property(otra => otra.CodigoEan).IsModified = true;

            foreach (var tomo in tomos.Where(tomo => tomo.FichaBibliotecaId == id))
            {
                var entradaTomo = db.Entry(tomo);
                entradaTomo.Property(otro => otro.Codigo).CurrentValue = codigo;
                entradaTomo.Property(otro => otro.Codigo).IsModified = true;
            }

            if (correccionLocal is null)
            {
                correccionLocal = new CorreccionLocal(Guid.NewGuid(), id);
                db.CorreccionesLocales.Add(correccionLocal);
            }

            correccionLocal.Marcar(
                titulo: obra.Titulo,
                coleccion: coleccion.Nombre,
                editorial: datos.Editorial,
                numero: datos.Numero,
                edicion: datos.Edicion,
                codigoEan: codigo);

            if (obraAnterior is not null
                && obraAnterior.Id != obra.Id
                && !fichas.Any(otra => otra.Id != id && otra.ObraId == obraAnterior.Id))
            {
                db.ObrasBiblioteca.Remove(obraAnterior);
                if (obraAnterior.ColeccionId != obra.ColeccionId
                    && !obras.Any(otra => otra.Id != obraAnterior.Id && otra.ColeccionId == obraAnterior.ColeccionId))
                {
                    var coleccionAnterior = colecciones.SingleOrDefault(otra => otra.Id == obraAnterior.ColeccionId);
                    if (coleccionAnterior is not null)
                    {
                        db.ColeccionesBiblioteca.Remove(coleccionAnterior);
                    }
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return ResultadoFichaBiblioteca.Conflicto(
                "ficha",
                "No se pudo guardar la ficha: choca con otra existente o con un tomo enlazado.");
        }

        return ResultadoFichaBiblioteca.Guardada(ADto(ficha, obra, coleccion));
    }

    public async Task<EstadoBorradoFicha> BorrarFichaAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var ficha = await db.FichasBiblioteca.SingleOrDefaultAsync(otra => otra.Id == id, cancellationToken);
        if (ficha is null)
        {
            await transaccion.RollbackAsync(cancellationToken);
            return EstadoBorradoFicha.NoEncontrada;
        }

        if (await db.Tomos.AsNoTracking().AnyAsync(tomo => tomo.FichaBibliotecaId == id, cancellationToken))
        {
            await transaccion.RollbackAsync(cancellationToken);
            return EstadoBorradoFicha.EnUso;
        }

        // Las asociaciones de cuenta son datos personales de la ficha; al borrar la
        // ficha del catálogo se retiran para no impedir su mantenimiento.
        var asociaciones = await db.AsociacionesCuenta
            .Where(asociacion => asociacion.FichaBibliotecaId == id)
            .ToListAsync(cancellationToken);
        if (asociaciones.Count > 0)
        {
            db.AsociacionesCuenta.RemoveRange(asociaciones);
        }

        var mapeos = await db.MapeosExternos
            .Where(mapeo => mapeo.FichaBibliotecaId == id)
            .ToListAsync(cancellationToken);
        if (mapeos.Count > 0)
        {
            db.MapeosExternos.RemoveRange(mapeos);
        }

        var correccionLocal = await db.CorreccionesLocales
            .SingleOrDefaultAsync(correccion => correccion.FichaBibliotecaId == id, cancellationToken);
        if (correccionLocal is not null)
        {
            db.CorreccionesLocales.Remove(correccionLocal);
        }

        var obra = await db.ObrasBiblioteca.SingleOrDefaultAsync(otra => otra.Id == ficha.ObraId, cancellationToken);
        db.FichasBiblioteca.Remove(ficha);

        if (obra is not null &&
            !await db.FichasBiblioteca.AsNoTracking().AnyAsync(
                otra => otra.Id != id && otra.ObraId == obra.Id,
                cancellationToken))
        {
            var otrasObras = await db.ObrasBiblioteca.AsNoTracking()
                .AnyAsync(otra => otra.Id != obra.Id && otra.ColeccionId == obra.ColeccionId, cancellationToken);
            db.ObrasBiblioteca.Remove(obra);

            if (!otrasObras)
            {
                var coleccion = await db.ColeccionesBiblioteca.SingleOrDefaultAsync(
                    otra => otra.Id == obra.ColeccionId,
                    cancellationToken);
                if (coleccion is not null)
                {
                    db.ColeccionesBiblioteca.Remove(coleccion);
                }
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
            return EstadoBorradoFicha.Borrada;
        }
        catch (DbUpdateException)
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return EstadoBorradoFicha.EnUso;
        }
    }

    private static (DatosFichaBiblioteca? Datos, List<ErrorImportacionBiblioteca> Errores) ValidarEntrada(
        EntradaFichaBiblioteca entrada)
    {
        var errores = new List<ErrorImportacionBiblioteca>();

        var coleccion = Limpiar(entrada.Coleccion);
        if (coleccion is null)
        {
            errores.Add(new ErrorImportacionBiblioteca(0, "Coleccion", "La colección es obligatoria."));
        }
        else if (coleccion.Length > ColeccionBiblioteca.NombreMaximo)
        {
            errores.Add(new ErrorImportacionBiblioteca(
                0,
                "Coleccion",
                $"La colección no puede superar los {ColeccionBiblioteca.NombreMaximo} caracteres."));
        }

        var titulo = Limpiar(entrada.Titulo);
        if (titulo is null)
        {
            errores.Add(new ErrorImportacionBiblioteca(0, "Titulo", "El título es obligatorio."));
        }
        else if (titulo.Length > ObraBiblioteca.TituloMaximo)
        {
            errores.Add(new ErrorImportacionBiblioteca(
                0,
                "Titulo",
                $"El título no puede superar los {ObraBiblioteca.TituloMaximo} caracteres."));
        }

        var editorial = Limpiar(entrada.Editorial);
        if (editorial is null)
        {
            errores.Add(new ErrorImportacionBiblioteca(0, "Editorial", "La editorial es obligatoria."));
        }
        else if (editorial.Length > FichaBiblioteca.EditorialMaxima)
        {
            errores.Add(new ErrorImportacionBiblioteca(
                0,
                "Editorial",
                $"La editorial no puede superar los {FichaBiblioteca.EditorialMaxima} caracteres."));
        }

        if (entrada.Numero is <= 0)
        {
            errores.Add(new ErrorImportacionBiblioteca(
                0,
                "Numero",
                "El número debe ser un entero positivo o quedar vacío."));
        }

        var edicion = Limpiar(entrada.Edicion);
        if (edicion is not null && edicion.Length > FichaBiblioteca.EdicionMaxima)
        {
            errores.Add(new ErrorImportacionBiblioteca(
                0,
                "Edicion",
                $"La edición no puede superar los {FichaBiblioteca.EdicionMaxima} caracteres."));
        }

        string? codigoEan = null;
        var textoEan = Limpiar(entrada.CodigoEan);
        if (textoEan is not null)
        {
            try
            {
                codigoEan = new CodigoEan(textoEan).Valor;
            }
            catch (ArgumentException excepcion)
            {
                errores.Add(new ErrorImportacionBiblioteca(0, "CodigoEan", excepcion.Message));
            }
        }

        return errores.Count > 0 || coleccion is null || titulo is null || editorial is null
            ? (null, errores)
            : (new DatosFichaBiblioteca(coleccion, titulo, editorial, entrada.Numero, edicion, codigoEan), errores);
    }

    private static string? Limpiar(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static (ColeccionBiblioteca Coleccion, bool Nueva) ResolverColeccion(
        List<ColeccionBiblioteca> colecciones,
        string nombre)
    {
        var existente = colecciones.FirstOrDefault(
            coleccion => string.Equals(coleccion.Nombre.Trim(), nombre, StringComparison.OrdinalIgnoreCase));
        if (existente is not null)
        {
            return (existente, false);
        }

        return (new ColeccionBiblioteca(Guid.NewGuid(), nombre), true);
    }

    private static (ObraBiblioteca Obra, bool Nueva) ResolverObra(
        List<ObraBiblioteca> obras,
        Guid coleccionId,
        string titulo)
    {
        var existente = obras.FirstOrDefault(
            obra => obra.ColeccionId == coleccionId
                && string.Equals(obra.Titulo.Trim(), titulo, StringComparison.OrdinalIgnoreCase));
        if (existente is not null)
        {
            return (existente, false);
        }

        return (new ObraBiblioteca(Guid.NewGuid(), coleccionId, titulo), true);
    }

    private static bool ClaveFichaIgual(FichaBiblioteca ficha, DatosFichaBiblioteca datos) =>
        string.Equals(ficha.Editorial, datos.Editorial, StringComparison.OrdinalIgnoreCase)
        && ficha.Numero == datos.Numero
        && string.Equals(ficha.Edicion ?? string.Empty, datos.Edicion ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    private static FichaBibliotecaDto ADto(
        FichaBiblioteca ficha,
        ObraBiblioteca obra,
        ColeccionBiblioteca coleccion) =>
        new(
            ficha.Id,
            obra.Id,
            obra.Titulo,
            coleccion.Id,
            coleccion.Nombre,
            ficha.Editorial,
            ficha.Numero,
            ficha.Edicion,
            ficha.CodigoEan?.Valor);

    private sealed record DatosFichaBiblioteca(
        string Coleccion,
        string Titulo,
        string Editorial,
        int? Numero,
        string? Edicion,
        string? CodigoEan);
}
