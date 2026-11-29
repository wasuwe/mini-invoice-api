using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace MiniInvoice.IntegrationTests.Infrastructure;

/// <summary>
/// Makes the next SQL command whose text contains a given fragment fail with a
/// <see cref="TimeoutException"/>, which the SQL Server retrying execution strategy treats as
/// transient. Used to prove that retried transactions are correct, not just that they run.
/// </summary>
public sealed class FailOnceInterceptor : DbCommandInterceptor
{
    private string? _fragment;
    private int _failures;

    public int Failures => Volatile.Read(ref _failures);

    public void FailNext(string commandTextFragment) => Volatile.Write(ref _fragment, commandTextFragment);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        var fragment = Volatile.Read(ref _fragment);
        if (fragment is not null
            && command.CommandText.Contains(fragment, StringComparison.Ordinal)
            && Interlocked.CompareExchange(ref _fragment, null, fragment) == fragment)
        {
            Interlocked.Increment(ref _failures);
            throw new TimeoutException($"Simulated transient failure on: {fragment}");
        }

        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}
