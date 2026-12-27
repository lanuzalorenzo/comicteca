using Comicteca.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Comicteca.Infrastructure;

public sealed class ComictecaDbContext(DbContextOptions<ComictecaDbContext> options) : DbContext(options)
{
    public const string EditorialNormalizada = "EditorialNormalizada";
    public const string NumeroNormalizado = "NumeroNormalizado";
    public const string EdicionNormalizada = "EdicionNormalizada";

    public DbSet<Serie> Series => Set<Serie>();

    public DbSet<Tomo> Tomos => Set<Tomo>();

    public DbSet<Auditoria> RegistrosDeAuditoria => Set<Auditoria>();

    public DbSet<ColeccionBiblioteca> ColeccionesBiblioteca => Set<ColeccionBiblioteca>();

    public DbSet<ObraBiblioteca> ObrasBiblioteca => Set<ObraBiblioteca>();

    public DbSet<FichaBiblioteca> FichasBiblioteca => Set<FichaBiblioteca>();

    public DbSet<FilaEnCuarentena> Cuarentena => Set<FilaEnCuarentena>();

    public DbSet<AsociacionCuenta> AsociacionesCuenta => Set<AsociacionCuenta>();

    public DbSet<FuenteCatalogo> FuentesCatalogo => Set<FuenteCatalogo>();

    public DbSet<MapeoExterno> MapeosExternos => Set<MapeoExterno>();

    public DbSet<CorreccionLocal> CorreccionesLocales => Set<CorreccionLocal>();

    public DbSet<EjecucionSincronizacion> EjecucionesSincronizacion => Set<EjecucionSincronizacion>();

    public DbSet<ConflictoSincronizacion> ConflictosSincronizacion => Set<ConflictoSincronizacion>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        NormalizarFichas();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        NormalizarFichas();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(SqliteUnicodeLowerInterceptor.Instancia);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var comparadorCodigo = new ValueComparer<CodigoEan?>(
            (izquierdo, derecho) => izquierdo == null ? derecho == null : izquierdo.Equals(derecho),
            codigo => codigo == null ? 0 : codigo.GetHashCode(),
            codigo => codigo == null ? null : new CodigoEan(codigo.Valor));
        var conversionCodigo = new ValueConverter<CodigoEan?, string?>(
            codigo => codigo == null ? null : codigo.Valor,
            valor => valor == null ? null : new CodigoEan(valor));

        modelBuilder.Entity<Serie>(entidad =>
        {
            entidad.ToTable("Series");
            entidad.HasKey(serie => serie.Id);
            entidad.Property(serie => serie.Titulo).IsRequired().HasMaxLength(Serie.TituloMaximo);
            entidad.Property(serie => serie.Editorial).IsRequired().HasMaxLength(Serie.EditorialMaxima);
            entidad.HasIndex(serie => new { serie.Titulo, serie.Editorial }).IsUnique();
            entidad.HasMany(serie => serie.Tomos)
                .WithOne()
                .HasForeignKey(tomo => tomo.SerieId)
                .OnDelete(DeleteBehavior.Cascade);
            entidad.Navigation(serie => serie.Tomos).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<Tomo>(entidad =>
        {
            entidad.ToTable("Tomos");
            entidad.HasKey(tomo => tomo.Id);
            entidad.Property(tomo => tomo.EdicionHeredada).HasMaxLength(FichaBiblioteca.EdicionMaxima);
            var codigo = entidad.Property(tomo => tomo.Codigo).HasMaxLength(CodigoEan.Longitud);
            codigo.HasConversion(conversionCodigo);
            codigo.Metadata.SetValueComparer(comparadorCodigo);
            entidad.HasIndex(tomo => new { tomo.SerieId, tomo.NumeroHeredado });
            entidad.HasIndex(tomo => tomo.FichaBibliotecaId)
                .IsUnique()
                .HasFilter(FiltroNoNulo("FichaBibliotecaId"));
            entidad.HasIndex(tomo => tomo.Codigo)
                .IsUnique()
                .HasFilter(FiltroNoNulo("Codigo"));
            entidad.HasOne<FichaBiblioteca>()
                .WithMany()
                .HasForeignKey(tomo => tomo.FichaBibliotecaId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ColeccionBiblioteca>(entidad =>
        {
            entidad.ToTable("ColeccionesBiblioteca");
            entidad.HasKey(coleccion => coleccion.Id);
            entidad.Property(coleccion => coleccion.Nombre).IsRequired().HasMaxLength(ColeccionBiblioteca.NombreMaximo);
        });

        modelBuilder.Entity<ObraBiblioteca>(entidad =>
        {
            entidad.ToTable("ObrasBiblioteca");
            entidad.HasKey(obra => obra.Id);
            entidad.Property(obra => obra.Titulo).IsRequired().HasMaxLength(ObraBiblioteca.TituloMaximo);
            entidad.HasOne<ColeccionBiblioteca>()
                .WithMany()
                .HasForeignKey(obra => obra.ColeccionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FichaBiblioteca>(entidad =>
        {
            entidad.ToTable("FichasBiblioteca");
            entidad.HasKey(ficha => ficha.Id);
            entidad.Property(ficha => ficha.Editorial).IsRequired().HasMaxLength(FichaBiblioteca.EditorialMaxima);
            entidad.Property(ficha => ficha.Edicion).HasMaxLength(FichaBiblioteca.EdicionMaxima);
            var codigo = entidad.Property(ficha => ficha.CodigoEan).HasMaxLength(CodigoEan.Longitud);
            codigo.HasConversion(conversionCodigo);
            codigo.Metadata.SetValueComparer(comparadorCodigo);
            entidad.Property<string>(EditorialNormalizada)
                .IsRequired()
                .HasMaxLength(FichaBiblioteca.EditorialMaxima * 2);
            entidad.Property<int>(NumeroNormalizado).IsRequired();
            entidad.Property<string>(EdicionNormalizada)
                .IsRequired()
                .HasMaxLength(FichaBiblioteca.EdicionMaxima * 2);
            entidad.HasIndex(ficha => ficha.CodigoEan)
                .IsUnique()
                .HasFilter(FiltroNoNulo("CodigoEan"));
            entidad.HasIndex(
                    nameof(FichaBiblioteca.ObraId),
                    EditorialNormalizada,
                    NumeroNormalizado,
                    EdicionNormalizada)
                .IsUnique()
                .HasFilter(null);
            entidad.HasOne<ObraBiblioteca>()
                .WithMany()
                .HasForeignKey(ficha => ficha.ObraId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AsociacionCuenta>(entidad =>
        {
            entidad.ToTable("AsociacionesCuenta");
            entidad.HasKey(asociacion => asociacion.Id);
            entidad.Property(asociacion => asociacion.CuentaId)
                .IsRequired()
                .HasMaxLength(AsociacionCuenta.CuentaMaxima);
            entidad.HasIndex(asociacion => new { asociacion.CuentaId, asociacion.FichaBibliotecaId })
                .IsUnique();
            entidad.HasOne<FichaBiblioteca>()
                .WithMany()
                .HasForeignKey(asociacion => asociacion.FichaBibliotecaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FilaEnCuarentena>(entidad =>
        {
            entidad.ToTable("Cuarentena");
            entidad.HasKey(fila => fila.Id);
            entidad.Property(fila => fila.Serie).IsRequired().HasMaxLength(FilaEnCuarentena.SerieMaxima);
            entidad.Property(fila => fila.Editorial).IsRequired().HasMaxLength(FilaEnCuarentena.EditorialMaxima);
            entidad.Property(fila => fila.Edicion).HasMaxLength(FilaEnCuarentena.EdicionMaxima);
            var codigo = entidad.Property(fila => fila.Codigo).HasMaxLength(CodigoEan.Longitud);
            codigo.HasConversion(conversionCodigo);
            codigo.Metadata.SetValueComparer(comparadorCodigo);
        });

        modelBuilder.Entity<FuenteCatalogo>(entidad =>
        {
            entidad.ToTable("FuentesCatalogo");
            entidad.HasKey(fuente => fuente.Id);
            entidad.Property(fuente => fuente.Alias).IsRequired().HasMaxLength(FuenteCatalogo.AliasMaximo);
            entidad.Property(fuente => fuente.UltimoError).HasMaxLength(FuenteCatalogo.ErrorMaximo);
            entidad.HasIndex(fuente => fuente.Alias).IsUnique();
        });

        modelBuilder.Entity<MapeoExterno>(entidad =>
        {
            entidad.ToTable("MapeosExternos");
            entidad.HasKey(mapeo => mapeo.Id);
            entidad.Property(mapeo => mapeo.AliasFuente).IsRequired().HasMaxLength(MapeoExterno.AliasMaximo);
            entidad.Property(mapeo => mapeo.IdentificadorExterno)
                .IsRequired()
                .HasMaxLength(MapeoExterno.IdentificadorMaximo);
            entidad.Property(mapeo => mapeo.UrlOrigen).HasMaxLength(MapeoExterno.UrlMaxima);
            entidad.Property(mapeo => mapeo.Huella).IsRequired().HasMaxLength(MapeoExterno.HuellaMaxima);
            entidad.HasIndex(mapeo => new { mapeo.AliasFuente, mapeo.IdentificadorExterno }).IsUnique();
            entidad.HasIndex(mapeo => mapeo.FichaBibliotecaId);
            entidad.HasOne<FichaBiblioteca>()
                .WithMany()
                .HasForeignKey(mapeo => mapeo.FichaBibliotecaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CorreccionLocal>(entidad =>
        {
            entidad.ToTable("CorreccionesLocales");
            entidad.HasKey(correccion => correccion.Id);
            entidad.Property(correccion => correccion.Titulo).HasMaxLength(ObraBiblioteca.TituloMaximo);
            entidad.Property(correccion => correccion.Coleccion).HasMaxLength(ColeccionBiblioteca.NombreMaximo);
            entidad.Property(correccion => correccion.Editorial).HasMaxLength(FichaBiblioteca.EditorialMaxima);
            entidad.Property(correccion => correccion.Edicion).HasMaxLength(FichaBiblioteca.EdicionMaxima);
            var codigoCorreccion = entidad.Property(correccion => correccion.CodigoEan)
                .HasMaxLength(CodigoEan.Longitud);
            codigoCorreccion.HasConversion(conversionCodigo);
            codigoCorreccion.Metadata.SetValueComparer(comparadorCodigo);
            entidad.HasIndex(correccion => correccion.FichaBibliotecaId).IsUnique();
            entidad.HasOne<FichaBiblioteca>()
                .WithMany()
                .HasForeignKey(correccion => correccion.FichaBibliotecaId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<EjecucionSincronizacion>(entidad =>
        {
            entidad.ToTable("EjecucionesSincronizacion");
            entidad.HasKey(ejecucion => ejecucion.Id);
            entidad.Property(ejecucion => ejecucion.AliasFuente)
                .IsRequired()
                .HasMaxLength(EjecucionSincronizacion.AliasMaximo);
            entidad.Property(ejecucion => ejecucion.MensajeError)
                .HasMaxLength(EjecucionSincronizacion.MensajeMaximo);
            entidad.HasIndex(ejecucion => new { ejecucion.AliasFuente, ejecucion.FechaInicioUtc });
        });

        modelBuilder.Entity<ConflictoSincronizacion>(entidad =>
        {
            entidad.ToTable("ConflictosSincronizacion");
            entidad.HasKey(conflicto => conflicto.Id);
            entidad.Property(conflicto => conflicto.AliasFuente)
                .IsRequired()
                .HasMaxLength(ConflictoSincronizacion.AliasMaximo);
            entidad.Property(conflicto => conflicto.IdentificadorExterno)
                .IsRequired()
                .HasMaxLength(ConflictoSincronizacion.IdentificadorMaximo);
            entidad.Property(conflicto => conflicto.UrlOrigen)
                .HasMaxLength(ConflictoSincronizacion.UrlMaxima);
            entidad.Property(conflicto => conflicto.CandidatosIds)
                .HasMaxLength(ConflictoSincronizacion.CandidatosMaximo);
            entidad.Property(conflicto => conflicto.Coleccion)
                .IsRequired()
                .HasMaxLength(ColeccionBiblioteca.NombreMaximo);
            entidad.Property(conflicto => conflicto.Titulo)
                .IsRequired()
                .HasMaxLength(ObraBiblioteca.TituloMaximo);
            entidad.Property(conflicto => conflicto.Editorial)
                .IsRequired()
                .HasMaxLength(FichaBiblioteca.EditorialMaxima);
            entidad.Property(conflicto => conflicto.Edicion)
                .HasMaxLength(FichaBiblioteca.EdicionMaxima);
            var codigoConflicto = entidad.Property(conflicto => conflicto.CodigoEan)
                .HasMaxLength(CodigoEan.Longitud);
            codigoConflicto.HasConversion(conversionCodigo);
            codigoConflicto.Metadata.SetValueComparer(comparadorCodigo);
            entidad.Property(conflicto => conflicto.Huella)
                .IsRequired()
                .HasMaxLength(ConflictoSincronizacion.HuellaMaxima);
            entidad.Property(conflicto => conflicto.AccionResolucion).HasMaxLength(40);
            entidad.HasIndex(conflicto => new { conflicto.AliasFuente, conflicto.IdentificadorExterno, conflicto.Estado });
            entidad.HasIndex(conflicto => conflicto.FichaBibliotecaId);
            entidad.HasOne<FichaBiblioteca>()
                .WithMany()
                .HasForeignKey(conflicto => conflicto.FichaBibliotecaId)
                .IsRequired(false)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Auditoria>(entidad =>
        {
            entidad.ToTable("Auditoria");
            entidad.HasKey(fila => fila.Id);
            entidad.Property(fila => fila.Operacion).IsRequired().HasMaxLength(Auditoria.OperacionMaxima);
            entidad.Property(fila => fila.Entidad).IsRequired().HasMaxLength(Auditoria.EntidadMaxima);
            entidad.Property(fila => fila.Origen).IsRequired().HasMaxLength(Auditoria.OrigenMaximo);
            entidad.Property(fila => fila.Detalle).HasMaxLength(Auditoria.DetalleMaximo);
            entidad.Property(fila => fila.Cuenta).HasMaxLength(Auditoria.CuentaMaxima);
            entidad.HasIndex(fila => fila.FechaUtc);
            entidad.HasIndex(fila => fila.SerieId);
        });
    }

    private void NormalizarFichas()
    {
        foreach (var entrada in ChangeTracker.Entries<FichaBiblioteca>()
            .Where(entrada => entrada.State is EntityState.Added or EntityState.Modified))
        {
            var ficha = entrada.Entity;
            entrada.Property<string>(EditorialNormalizada).CurrentValue = ficha.Editorial.ToUpperInvariant();
            entrada.Property<int>(NumeroNormalizado).CurrentValue = ficha.Numero ?? 0;
            entrada.Property<string>(EdicionNormalizada).CurrentValue = ficha.Edicion is null
                ? string.Empty
                : ficha.Edicion.ToUpperInvariant();
        }
    }

    private string FiltroNoNulo(string columna) =>
        Database.ProviderName == "Microsoft.EntityFrameworkCore.SqlServer"
            ? $"[{columna}] IS NOT NULL"
            : $"\"{columna}\" IS NOT NULL";
}
