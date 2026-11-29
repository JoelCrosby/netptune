using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

using Netptune.Data.Contexts;
using Netptune.SeedData;

namespace Netptune.UnitTests.Netptune.SeedData;

// Runs SeedPlan without a database. Where SeedDataRunner calls SaveChanges at a save point, this hands out
// sequential keys to the added rows instead, which lets EF fix up the foreign keys exactly as a real save would.
// Anything that needs the database itself (unique and check constraints, interceptors, raw SQL) is covered by
// SeedDataRunnerTests in the integration tests instead.
public static class SeedDataHarness
{
    public static Task<SeedContext> Run(CancellationToken cancellationToken)
    {
        return Run(DateTime.UtcNow, _ => { }, cancellationToken);
    }

    public static Task<SeedContext> Run(DateTime now, CancellationToken cancellationToken)
    {
        return Run(now, _ => { }, cancellationToken);
    }

    public static async Task<SeedContext> Run(
        DateTime now,
        Action<IServiceCollection> configureServices,
        CancellationToken cancellationToken)
    {
        var services = new ServiceCollection();
        var seedContext = new SeedContext(now);

        services.AddSingleton(seedContext);
        services.AddNetptuneSeedData();
        services.AddScoped<ISeedSqlExecutor, NoOpSeedSqlExecutor>();
        configureServices(services);

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await using var dbContext = new DataContext();
        var pipeline = new SeedPipeline(scope.ServiceProvider.GetServices<ISeeder>());
        var keySequences = new Dictionary<Type, long>();

        Task Save(CancellationToken _)
        {
            SimulateSave(dbContext, keySequences);

            return Task.CompletedTask;
        }

        await pipeline.RunAsync(SeedPlan.InTransaction, dbContext, seedContext, Save, cancellationToken);
        await pipeline.RunAsync(SeedPlan.AfterCommit, dbContext, seedContext, Save, cancellationToken);

        return seedContext;
    }

    private static void SimulateSave(DataContext dbContext, Dictionary<Type, long> keySequences)
    {
        dbContext.ChangeTracker.DetectChanges();

        var addedEntries = dbContext.ChangeTracker
            .Entries()
            .Where(entry => entry.State == EntityState.Added)
            .ToList();

        foreach (var entry in addedEntries)
        {
            var key = entry.Metadata.FindPrimaryKey();
            var keyProperty = key?.Properties.Count == 1 ? key.Properties[0] : null;
            var isGeneratedKey = keyProperty is not null && keyProperty.ValueGenerated != ValueGenerated.Never;
            var isNumericKey = keyProperty?.ClrType == typeof(int) || keyProperty?.ClrType == typeof(long);
            var needsKey = isGeneratedKey && isNumericKey;

            if (!needsKey)
            {
                continue;
            }

            var keyEntry = entry.Property(keyProperty!.Name);
            var clrType = entry.Metadata.ClrType;
            var next = keySequences.GetValueOrDefault(clrType) + 1;

            keySequences[clrType] = next;
            var keyValue = keyProperty.ClrType == typeof(int) ? (object)(int)next : next;

            keyEntry.CurrentValue = keyValue;
            keyEntry.IsTemporary = false;
        }

        dbContext.ChangeTracker.DetectChanges();
        dbContext.ChangeTracker.AcceptAllChanges();
    }
}
