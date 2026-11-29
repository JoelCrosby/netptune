using Netptune.SeedData;

namespace Netptune.UnitTests.Netptune.SeedData;

public sealed class NoOpSeedSqlExecutor : ISeedSqlExecutor
{
    public Task ExecuteAsync(FormattableString sql, CancellationToken ct) => Task.CompletedTask;
}
