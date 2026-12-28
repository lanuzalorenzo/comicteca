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
