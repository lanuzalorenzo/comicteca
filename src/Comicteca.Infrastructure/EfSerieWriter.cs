using Comicteca.Application;
using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Infrastructure;

public sealed class EfSerieWriter(ComictecaDbContext db) : ISerieWriter
{
    public async Task<Guid?> CrearSerieAsync(string titulo, string editorial, CancellationToken cancellationToken = default)
    {
        var serie = new Serie(Guid.NewGuid(), titulo, editorial);

        var existe = await db.Series.AsNoTracking().AnyAsync(
            otra => otra.Titulo == serie.Titulo && otra.Editorial == serie.Editorial,
            cancellationToken);

        if (existe)
        {
            return null;
        }

        db.Series.Add(serie);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Otra petición puede haber creado la misma serie entre la comprobación y el guardado.
            db.Entry(serie).State = EntityState.Detached;
            var choca = await db.Series.AsNoTracking().AnyAsync(
                otra => otra.Titulo == serie.Titulo && otra.Editorial == serie.Editorial,
                cancellationToken);

            if (choca)
            {
                return null;
            }

            throw;
        }

        return serie.Id;
    }

    public async Task<bool> BorrarSerieAsync(Guid id, CancellationToken cancellationToken = default)
    {
        // Los tomos se cargan para contarlos en la auditoría: la cascada la ejecuta la base
        // y no pasa por el ChangeTracker, así que sin esta carga el rastro diría cero.
        var serie = await db.Series
            .Include(otra => otra.Tomos)
            .SingleOrDefaultAsync(otra => otra.Id == id, cancellationToken);

        if (serie is null)
        {
            return false;
        }

        db.Series.Remove(serie);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }

        return true;
    }

    public async Task<AltaTomo> AgregarTomoAsync(Guid serieId, Guid fichaBibliotecaId, CancellationToken cancellationToken = default)
    {
        if (fichaBibliotecaId == Guid.Empty)
        {
            throw new ArgumentException("La ficha de Biblioteca es obligatoria.", nameof(fichaBibliotecaId));
        }

        var serie = await db.Series
            .Include(otra => otra.Tomos)
            .SingleOrDefaultAsync(otra => otra.Id == serieId, cancellationToken);

        if (serie is null)
        {
            return new AltaTomo(EstadoAltaTomo.NoEncontrado);
        }

        var ficha = await db.FichasBiblioteca
            .AsNoTracking()
            .SingleOrDefaultAsync(candidata => candidata.Id == fichaBibliotecaId, cancellationToken);

        if (ficha is null)
        {
            return new AltaTomo(EstadoAltaTomo.NoEncontrado);
        }

        var yaVinculada = await db.Tomos
            .AsNoTracking()
            .AnyAsync(tomo => tomo.FichaBibliotecaId == ficha.Id, cancellationToken);

        if (yaVinculada)
        {
            return new AltaTomo(EstadoAltaTomo.FichaDuplicada);
        }

        if (ficha.CodigoEan is not null &&
            await db.Tomos.AsNoTracking().AnyAsync(tomo => tomo.Codigo == ficha.CodigoEan, cancellationToken))
        {
            return new AltaTomo(EstadoAltaTomo.CodigoDuplicado);
        }

        var tomo = serie.AgregarTomo(ficha.Id, ficha.CodigoEan);
        db.Tomos.Add(tomo);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Otra petición pudo vincular la misma ficha o el mismo código entre
            // la comprobación y el guardado.
            db.Entry(tomo).State = EntityState.Detached;
            var choca = await db.Tomos
                .AsNoTracking()
                .AnyAsync(otro => otro.FichaBibliotecaId == ficha.Id, cancellationToken);

            if (choca)
            {
                return new AltaTomo(EstadoAltaTomo.FichaDuplicada);
            }

            if (ficha.CodigoEan is not null &&
                await db.Tomos.AsNoTracking().AnyAsync(otro => otro.Codigo == ficha.CodigoEan, cancellationToken))
            {
                return new AltaTomo(EstadoAltaTomo.CodigoDuplicado);
            }

            throw;
        }

        return new AltaTomo(EstadoAltaTomo.Creado, tomo.Id);
    }

    public async Task<AltaTomo> AgregarTomoDeFichaAsync(
        Guid fichaBibliotecaId,
        CancellationToken cancellationToken = default)
    {
        if (fichaBibliotecaId == Guid.Empty)
        {
            throw new ArgumentException("La ficha de Biblioteca es obligatoria.", nameof(fichaBibliotecaId));
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(cancellationToken);

        var fila = await (
                from ficha in db.FichasBiblioteca.AsNoTracking()
                join obra in db.ObrasBiblioteca.AsNoTracking() on ficha.ObraId equals obra.Id
                where ficha.Id == fichaBibliotecaId
                select new { Ficha = ficha, Titulo = obra.Titulo })
            .SingleOrDefaultAsync(cancellationToken);

        if (fila is null)
        {
            await transaccion.RollbackAsync(cancellationToken);
            return new AltaTomo(EstadoAltaTomo.NoEncontrado);
        }

        if (await db.Tomos.AsNoTracking().AnyAsync(tomo => tomo.FichaBibliotecaId == fichaBibliotecaId, cancellationToken))
        {
            await transaccion.RollbackAsync(cancellationToken);
            return new AltaTomo(EstadoAltaTomo.FichaDuplicada);
        }

        if (fila.Ficha.CodigoEan is not null &&
            await db.Tomos.AsNoTracking().AnyAsync(tomo => tomo.Codigo == fila.Ficha.CodigoEan, cancellationToken))
        {
            await transaccion.RollbackAsync(cancellationToken);
            return new AltaTomo(EstadoAltaTomo.CodigoDuplicado);
        }

        var series = await db.Series.Include(serie => serie.Tomos).ToListAsync(cancellationToken);
        var serie = series.FirstOrDefault(candidata =>
            string.Equals(candidata.Titulo.Trim(), fila.Titulo.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(candidata.Editorial.Trim(), fila.Ficha.Editorial.Trim(), StringComparison.OrdinalIgnoreCase));

        if (serie is null)
        {
            serie = new Serie(Guid.NewGuid(), fila.Titulo, fila.Ficha.Editorial);
            db.Series.Add(serie);
        }

        var tomo = serie.AgregarTomo(fila.Ficha.Id, fila.Ficha.CodigoEan);
        db.Tomos.Add(tomo);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaccion.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaccion.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();

            if (await db.Tomos.AsNoTracking().AnyAsync(
                    otro => otro.FichaBibliotecaId == fichaBibliotecaId,
                    cancellationToken))
            {
                return new AltaTomo(EstadoAltaTomo.FichaDuplicada);
            }

            if (fila.Ficha.CodigoEan is not null &&
                await db.Tomos.AsNoTracking().AnyAsync(
                    otro => otro.Codigo == fila.Ficha.CodigoEan,
                    cancellationToken))
            {
                return new AltaTomo(EstadoAltaTomo.CodigoDuplicado);
            }

            throw;
        }

        return new AltaTomo(EstadoAltaTomo.Creado, tomo.Id, serie.Id);
    }

    public async Task<bool> BorrarTomoAsync(Guid serieId, Guid tomoId, CancellationToken cancellationToken = default)
    {
        var tomo = await db.Tomos.SingleOrDefaultAsync(
            otro => otro.Id == tomoId && otro.SerieId == serieId,
            cancellationToken);

        if (tomo is null)
        {
            return false;
        }

        db.Tomos.Remove(tomo);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }

        return true;
    }
}
