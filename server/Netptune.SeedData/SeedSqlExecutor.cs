using Microsoft.EntityFrameworkCore;

using Netptune.Data.Contexts;

namespace Netptune.SeedData;

public sealed class SeedSqlExecutor : ISeedSqlExecutor
{
    private readonly DataContext DbContext;

    public SeedSqlExecutor(DataContext dbContext)
    {
        DbContext = dbContext;
    }

    public async Task ExecuteAsync(FormattableString sql, CancellationToken ct)
    {
        await DbContext.Database.ExecuteSqlAsync(sql, ct);
    }
}
