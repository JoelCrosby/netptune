namespace Netptune.SeedData;

// Writes the database directly, past DataContext's timestamp interceptor. The harness has no database, so it
// swaps in one that does nothing.
public interface ISeedSqlExecutor
{
    Task ExecuteAsync(FormattableString sql, CancellationToken ct);
}
