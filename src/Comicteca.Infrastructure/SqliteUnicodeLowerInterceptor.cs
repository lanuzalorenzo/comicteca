using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Comicteca.Infrastructure;

/// <summary>
/// SQLite solo pliega las mayúsculas ASCII en <c>LOWER()</c>; el filtro del
/// listado traduce <c>ToLower()</c> a esa función y debe coincidir con
/// <c>ToLowerInvariant()</c> en C# también con tildes. SQL Server ya lo hace
/// con su intercalación, así que aquí solo se toca una conexión SQLite.
/// </summary>
public sealed class SqliteUnicodeLowerInterceptor : DbConnectionInterceptor
{
    public static SqliteUnicodeLowerInterceptor Instancia { get; } = new();

    private SqliteUnicodeLowerInterceptor()
    {
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        Registrar(connection);
        base.ConnectionOpened(connection, eventData);
    }

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Registrar(connection);
        return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    private static void Registrar(DbConnection connection)
    {
        if (connection is SqliteConnection sqlite)
        {
            sqlite.CreateFunction<string?, string?>(
                "lower",
                valor => valor?.ToLowerInvariant(),
                isDeterministic: true);
        }
    }
}
