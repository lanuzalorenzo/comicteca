using Comicteca.Api;
using Comicteca.Infrastructure.SqlServer;
using Microsoft.EntityFrameworkCore;

namespace Comicteca.Tests;

public sealed class ProveedorTests
{
    [Fact]
    public void Sqlite_sin_cadena_usa_el_archivo_local() =>
        Assert.Equal(ConfiguracionDatos.CadenaPorDefecto, ConfiguracionDatos.Cadena(cadena: null));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sqlite_sin_cadena_o_en_blanco_usa_el_archivo_local(string? cadena) =>
        Assert.Equal(ConfiguracionDatos.CadenaPorDefecto, ConfiguracionDatos.Cadena(cadena));

    [Fact]
    public void Sqlite_usa_la_cadena_recortada_tal_cual() =>
        Assert.Equal(
            "Data Source=/data/comicteca.db",
            ConfiguracionDatos.Cadena("  Data Source=/data/comicteca.db  "));

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Sqlite", false)]
    [InlineData("sqlite", false)]
    [InlineData("SqlServer", true)]
    [InlineData("sqlserver", true)]
    public void Reconoce_el_proveedor_de_datos(string? proveedor, bool esperado) =>
        Assert.Equal(esperado, ConfiguracionDatos.UsaSqlServer(proveedor));

    [Fact]
    public void Rechaza_un_proveedor_desconocido()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => ConfiguracionDatos.UsaSqlServer("Postgres"));

        Assert.Contains("Proveedor de datos desconocido", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SqlServer_exige_cadena_y_sin_credencial_sin_metodo_no_vale()
    {
        var sinCadena = Assert.Throws<InvalidOperationException>(
            () => ConfiguracionDatos.Cadena(null, usarSqlServer: true));
        Assert.Contains("Comicteca", sinCadena.Message, StringComparison.Ordinal);

        var sinAutenticacion = Assert.Throws<InvalidOperationException>(
            () => ConfiguracionDatos.Cadena("Server=localhost;Database=comicteca", usarSqlServer: true));
        Assert.Contains("Authentication", sinAutenticacion.Message, StringComparison.Ordinal);

        Assert.Equal(
            "Server=localhost;Database=comicteca;Authentication=Active Directory Default",
            ConfiguracionDatos.Cadena(
                "  Server=localhost;Database=comicteca;Authentication=Active Directory Default  ",
                usarSqlServer: true));

        Assert.Equal(
            "Server=localhost;Database=comicteca;User Id=sa;Password=secreto",
            ConfiguracionDatos.Cadena(
                "Server=localhost;Database=comicteca;User Id=sa;Password=secreto",
                usarSqlServer: true));
    }

    [Fact]
    public void SqlServer_exige_cadena_de_migraciones_distinta()
    {
        Assert.Null(ConfiguracionDatos.CadenaMigraciones(null, usarSqlServer: false));

        var error = Assert.Throws<InvalidOperationException>(
            () => ConfiguracionDatos.CadenaMigraciones(null, usarSqlServer: true));
        Assert.Contains("ComictecaMigraciones", error.Message, StringComparison.Ordinal);

        const string aplicacion = "Server=localhost;Database=comicteca;Authentication=Active Directory Managed Identity";
        const string migraciones = "Server=localhost;Database=comicteca;Authentication=Active Directory Default";
        Assert.Equal(
            migraciones,
            ConfiguracionDatos.CadenaMigraciones(migraciones, usarSqlServer: true, aplicacion));
    }

    [Fact]
    public void SqlServer_rechaza_migraciones_con_la_misma_cadena_que_la_aplicacion()
    {
        const string aplicacion = "Server=localhost;Database=comicteca;Authentication=Active Directory Default";
        const string mismaReordenada = "Database=comicteca;Server=localhost;Authentication=Active Directory Default;Pooling=false";

        var error = Assert.Throws<InvalidOperationException>(
            () => ConfiguracionDatos.CadenaMigraciones(mismaReordenada, usarSqlServer: true, aplicacion));

        Assert.Contains("no puede ser la misma", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Usar_sql_server_apaga_agrupacion_y_fija_cifrado_strict()
    {
        var cadena = SqlServerComicteca.SinAgrupacion(
            "Server=localhost;Database=comicteca;Authentication=Active Directory Default;TrustServerCertificate=True;Encrypt=True");
        var constructor = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(cadena);

        Assert.False(constructor.Pooling);
        Assert.Equal(Microsoft.Data.SqlClient.SqlConnectionEncryptOption.Strict, constructor.Encrypt);
        Assert.False(constructor.TrustServerCertificate);
    }

    [Fact]
    public void MismaCadena_ignora_el_orden_y_el_agrupado()
    {
        Assert.True(SqlServerComicteca.MismaCadena(
            "Server=localhost;Database=comicteca;Authentication=Active Directory Default",
            "Database=comicteca;Server=localhost;Authentication=Active Directory Default;Pooling=false"));
        Assert.False(SqlServerComicteca.MismaCadena(
            "Server=localhost;Database=comicteca;Authentication=Active Directory Default",
            "Server=localhost;Database=comicteca;Authentication=Active Directory Managed Identity"));
    }

    [Fact]
    public void Las_migraciones_sql_server_terminan_en_el_modelo_actual_sin_fuentes_externas()
    {
        using var db = new SqlServerDesignTimeFactory().CreateDbContext([]);

        var migraciones = db.Database.GetMigrations().ToList();
        Assert.Equal(5, migraciones.Count);
        Assert.EndsWith("AsociacionesCuenta", migraciones[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(migraciones, m => m.Contains("ProcedenciaExternas", StringComparison.Ordinal));

        var entidades = db.Model.GetEntityTypes()
            .Select(entidad => entidad.ClrType.Name)
            .ToList();
        Assert.Equal(
            [
                "AsociacionCuenta",
                "Auditoria",
                "ColeccionBiblioteca",
                "FichaBiblioteca",
                "FilaEnCuarentena",
                "ObraBiblioteca",
                "Serie",
                "Tomo",
            ],
            entidades.Order().ToList());
    }

    [Fact]
    public void El_snapshot_sql_server_es_el_ultimo_modelo_migrado()
    {
        using var db = new SqlServerDesignTimeFactory().CreateDbContext([]);

        Assert.False(db.Database.HasPendingModelChanges());
    }
}
