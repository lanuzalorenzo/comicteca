using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Comicteca.Tests;

/// <summary>
/// Presupuesto de conexiones y transacciones con <c>Pooling=False</c>: cada
/// operación abre y cierra como mucho una conexión y declara una transacción
/// explícita cuando comprueba y guarda.
/// </summary>
internal sealed class ContadorDeConexiones : DbConnectionInterceptor
{
    private int _abiertas;
    private int _cerradas;

    public int Abiertas => Volatile.Read(ref _abiertas);

    public int Cerradas => Volatile.Read(ref _cerradas);

    public void Reiniciar()
    {
        Interlocked.Exchange(ref _abiertas, 0);
        Interlocked.Exchange(ref _cerradas, 0);
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        Interlocked.Increment(ref _abiertas);
        base.ConnectionOpened(connection, eventData);
    }

    public override Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _abiertas);
        return base.ConnectionOpenedAsync(connection, eventData, cancellationToken);
    }

    public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData)
    {
        Interlocked.Increment(ref _cerradas);
        base.ConnectionClosed(connection, eventData);
    }

    public override Task ConnectionClosedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData)
    {
        Interlocked.Increment(ref _cerradas);
        return base.ConnectionClosedAsync(connection, eventData);
    }
}

internal sealed class ContadorDeComandos : DbCommandInterceptor
{
    private int _comandos;

    public int Comandos => Volatile.Read(ref _comandos);

    public void Reiniciar() => Interlocked.Exchange(ref _comandos, 0);

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Anotar();
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Anotar();
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result)
    {
        Anotar();
        return base.ScalarExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Anotar();
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result)
    {
        Anotar();
        return base.NonQueryExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Anotar();
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    private void Anotar() => Interlocked.Increment(ref _comandos);
}

internal sealed class ContadorDeTransacciones : DbTransactionInterceptor
{
    private int _iniciadas;
    private int _confirmadas;
    private int _revertidas;

    public int Iniciadas => Volatile.Read(ref _iniciadas);

    public int Confirmadas => Volatile.Read(ref _confirmadas);

    public int Revertidas => Volatile.Read(ref _revertidas);

    public void Reiniciar()
    {
        Interlocked.Exchange(ref _iniciadas, 0);
        Interlocked.Exchange(ref _confirmadas, 0);
        Interlocked.Exchange(ref _revertidas, 0);
    }

    public override DbTransaction TransactionStarted(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction startTransaction)
    {
        Interlocked.Increment(ref _iniciadas);
        return base.TransactionStarted(connection, eventData, startTransaction);
    }

    public override ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction startTransaction,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _iniciadas);
        return base.TransactionStartedAsync(connection, eventData, startTransaction, cancellationToken);
    }

    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        Interlocked.Increment(ref _confirmadas);
        base.TransactionCommitted(transaction, eventData);
    }

    public override Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _confirmadas);
        return base.TransactionCommittedAsync(transaction, eventData, cancellationToken);
    }

    public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
    {
        Interlocked.Increment(ref _revertidas);
        base.TransactionRolledBack(transaction, eventData);
    }

    public override Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _revertidas);
        return base.TransactionRolledBackAsync(transaction, eventData, cancellationToken);
    }
}
