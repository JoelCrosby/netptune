using System.Diagnostics;

using Microsoft.EntityFrameworkCore;

using Netptune.Core.Authorization;
using Netptune.Data;
using Netptune.Data.Contexts;
using Netptune.SeedData.Seeders;

namespace Netptune.SeedData;

public sealed class SeedDataRunner
{
    private readonly DataContext DbContext;
    private readonly IEnumerable<ISeeder> Seeders;
    private readonly TimeProvider Clock;
    private readonly ILogger<SeedDataRunner> Logger;

    public SeedDataRunner(
        DataContext dbContext,
        IEnumerable<ISeeder> seeders,
        TimeProvider clock,
        ILogger<SeedDataRunner> logger)
    {
        DbContext = dbContext;
        Seeders = seeders;
        Clock = clock;
        Logger = logger;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        Logger.LogInformation("{Service} starting data seed execution", nameof(SeedDataRunner));

        var timer = Stopwatch.StartNew();
        var connectionString = DbContext.Database.GetConnectionString();

        SeedTargetGuard.EnsureLocal(connectionString);

        await DatabaseSchema.EnsureCreatedAsync(DbContext, ct);

        var now = Clock.GetUtcNow().UtcDateTime;
        var pipeline = new SeedPipeline(Seeders);
        var hasUsers = await DbContext.Users.AnyAsync(ct);

        if (hasUsers)
        {
            await SyncOwnerPermissions(ct);
            await RunAfterCommit(pipeline, () => LoadCommittedSeed(now, ct), ct);
            Logger.LogInformation("{Service} data already present, skipping seed", nameof(SeedDataRunner));

            return;
        }

        var strategy = DbContext.Database.CreateExecutionStrategy();
        var seedContext = await strategy.ExecuteAsync(() => SeedInTransaction(pipeline, now, ct));

        await RunAfterCommit(pipeline, () => Task.FromResult(seedContext), ct);

        timer.Stop();

        Logger.LogInformation("{Service} finished execution in {Elapsed}", nameof(SeedDataRunner), $"{timer.ElapsedMilliseconds:N}ms");
    }

    // Retried whole by the execution strategy, so each attempt starts from an empty change tracker and context
    // rather than the rows a failed attempt left behind.
    private async Task<SeedContext> SeedInTransaction(SeedPipeline pipeline, DateTime now, CancellationToken ct)
    {
        DbContext.ChangeTracker.Clear();

        var seedContext = new SeedContext(now);

        await DbContext.Database.BeginTransactionAsync(ct);

        try
        {
            await pipeline.RunAsync(SeedPlan.InTransaction, DbContext, seedContext, Save, ct);
            await DbContext.Database.CommitTransactionAsync(ct);
        }
        catch
        {
            await DbContext.Database.RollbackTransactionAsync(ct);
            throw;
        }

        return seedContext;
    }

    // The after-commit steps produce optional artefacts and skip what already exists, so they run on every start
    // and a failure is left for the next one to repair.
    private async Task RunAfterCommit(SeedPipeline pipeline, Func<Task<SeedContext>> loadSeedContext, CancellationToken ct)
    {
        try
        {
            var seedContext = await loadSeedContext();

            await pipeline.RunAsync(SeedPlan.AfterCommit, DbContext, seedContext, Save, ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            DbContext.ChangeTracker.Clear();
            Logger.LogError(exception, "{Service} could not finish the after-commit seed steps", nameof(SeedDataRunner));
        }
    }

    // Holds only what the SeedPlan.AfterCommit steps read.
    private async Task<SeedContext> LoadCommittedSeed(DateTime now, CancellationToken ct)
    {
        var seedContext = new SeedContext(now);
        var workspaces = await DbContext.Workspaces.IgnoreQueryFilters().ToListAsync(ct);
        var loginUser = await DbContext.Users.SingleAsync(user => user.Id == UserSeeder.LoginUserId, ct);
        var exportDefinitions = await DbContext.ExportDefinitions.IgnoreQueryFilters().ToListAsync(ct);
        var exportJobs = await DbContext.ExportJobs.IgnoreQueryFilters().ToListAsync(ct);

        seedContext.Workspaces.AddRange(workspaces);
        seedContext.Users.Add(loginUser);
        seedContext.ExportDefinitions.AddRange(exportDefinitions);
        seedContext.ExportJobs.AddRange(exportJobs);

        return seedContext;
    }

    private async Task Save(CancellationToken ct)
    {
        await DbContext.SaveChangesAsync(ct);
    }

    private async Task SyncOwnerPermissions(CancellationToken ct)
    {
        var owners = await DbContext.WorkspaceAppUsers
            .Where(workspaceUser => workspaceUser.Role == WorkspaceRole.Owner)
            .ToListAsync(ct);
        var ownerPermissions = WorkspaceRolePermissions.GetDefaultPermissions(WorkspaceRole.Owner);

        foreach (var owner in owners)
        {
            owner.Permissions = ownerPermissions.ToList();
        }

        await DbContext.SaveChangesAsync(ct);
    }
}
