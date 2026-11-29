extern alias seeddata;

using FluentAssertions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Services;
using Netptune.Data.Configuration;
using Netptune.Data.Contexts;
using Netptune.IntegrationTests.TestServices;
using Netptune.Transfer.Entities;

using Testcontainers.PostgreSql;

using Xunit;

using seeddata::Netptune.SeedData;

namespace Netptune.IntegrationTests.Seeding;

// Its own container rather than NetptuneFixture's database, which the endpoint tests seed and read as shared
// state. The unit harness never touches a database, so this is where the constraints and interceptors are met.
public sealed class SeedDataRunnerTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer DbContainer = new PostgreSqlBuilder("postgres:18.3").Build();

    private const string RemoteConnectionString = "Host=db.example.com;Database=netptune;Username=postgres";

    private ServiceProvider Provider = null!;

    private sealed record SeedCounts
    {
        public int Users { get; init; }

        public int Tasks { get; init; }

        public int EventRecords { get; init; }

        public int Notifications { get; init; }

        public int ActivityEntries { get; init; }

        public int StreamHeads { get; init; }

        public int Relations { get; init; }

        public int ExportJobs { get; init; }
    }

    public async ValueTask InitializeAsync()
    {
        await DbContainer.StartAsync();

        var services = new ServiceCollection();
        var connectionString = DbContainer.GetConnectionString();

        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddNetptuneData(options =>
        {
            options.ConnectionString = connectionString;
            options.EnsureCreatedOnStartup = false;
        });
        services.AddNetptuneSeedData();
        services.AddSingleton<IStorageService, TestStorageService>();
        services.AddNetptuneSeedFiles();
        services.AddNetptuneSeedExport(connectionString);

        Provider = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await Provider.DisposeAsync();
        await DbContainer.DisposeAsync();
    }

    [Fact]
    public async Task RunAsync_ShouldSeedAFreshDatabase_AndLeaveItAloneOnASecondRun()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunSeed(cancellationToken);

        var firstCounts = await CountRows(cancellationToken);

        await using var scope = Provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<DataContext>();
        var relationsByType = await db.ProjectTaskRelations
            .GroupBy(relation => relation.RelationType!.Key)
            .Select(group => new { Key = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var unsequencedCanonicalEvents = await db.EventRecords
            .Where(record => record.EventKey != EventKeys.EntityActivityRecorded)
            .CountAsync(record => record.SubjectSequence == null, cancellationToken);
        var headsBehindTheirStream = await db.EventStreamHeads
            .CountAsync(head => db.EventRecords
                .Where(record => record.WorkspaceId == head.WorkspaceId)
                .Where(record => record.SubjectType == head.SubjectType && record.SubjectId == head.SubjectId)
                .Max(record => record.SubjectSequence) != head.CurrentSequence, cancellationToken);
        var staleNudges = await db.AutomationRuns
            .Where(run => run.TriggerType == AutomationTriggerType.TaskInactiveFor)
            .Select(run => new { run.IdempotencyKey, run.EntityId })
            .ToListAsync(cancellationToken);
        var nudgedTaskIds = staleNudges.Select(run => run.EntityId!.Value).ToList();
        var nudgedTaskUpdatedAts = await db.ProjectTasks
            .IgnoreQueryFilters()
            .Where(task => nudgedTaskIds.Contains(task.Id))
            .ToDictionaryAsync(task => task.Id, task => task.UpdatedAt ?? task.CreatedAt, cancellationToken);
        var archivedPages = await db.Pages
            .IgnoreQueryFilters()
            .Where(page => page.IsDeleted)
            .Select(page => new { page.Id, page.UpdatedAt })
            .ToListAsync(cancellationToken);
        var archivedPageIds = archivedPages.Select(page => page.Id.ToString()).ToList();
        var pageSubjectType = EventEntityTypes.From(EntityType.Page);
        var lastPageEventTimes = await db.EventRecords
            .Where(record => record.SubjectType == pageSubjectType && archivedPageIds.Contains(record.SubjectId!))
            .GroupBy(record => record.SubjectId!)
            .Select(group => new { PageId = group.Key, OccurredAt = group.Max(record => record.OccurredAt) })
            .ToDictionaryAsync(group => int.Parse(group.PageId), group => group.OccurredAt, cancellationToken);
        var recentlyEditedBefore = DateTime.UtcNow.AddHours(-1);
        var tasksStampedBySeedRun = await db.ProjectTasks
            .IgnoreQueryFilters()
            .CountAsync(task => task.UpdatedAt > recentlyEditedBefore, cancellationToken);

        firstCounts.Users.Should().BeGreaterThan(7);
        firstCounts.Tasks.Should().BeGreaterThan(280);
        firstCounts.EventRecords.Should().BeGreaterThan(1000);
        firstCounts.Notifications.Should().BePositive();
        firstCounts.ActivityEntries.Should().BePositive();
        firstCounts.StreamHeads.Should().BePositive();
        relationsByType.Keys.Should().BeEquivalentTo(["parent-of", "blocks", "relates-to", "duplicates"]);
        relationsByType["relates-to"].Should().BeGreaterThan(relationsByType["parent-of"]);
        unsequencedCanonicalEvents.Should().Be(0);
        headsBehindTheirStream.Should().Be(0);
        tasksStampedBySeedRun.Should().BeLessThan(firstCounts.Tasks / 10);
        firstCounts.ExportJobs.Should().Be(1);
        archivedPages.Should().NotBeEmpty();
        archivedPages.Should().OnlyContain(page => page.UpdatedAt == lastPageEventTimes[page.Id]);
        staleNudges.Should().NotBeEmpty();
        staleNudges.Should().OnlyContain(run => run.IdempotencyKey.EndsWith(InactiveKeySuffix(nudgedTaskUpdatedAts[run.EntityId!.Value])));

        await RunSeed(cancellationToken);

        var secondCounts = await CountRows(cancellationToken);

        secondCounts.Should().Be(firstCounts);
    }

    [Fact]
    public async Task RunAsync_ShouldRecreateTheExportJob_WhenAnEarlierRunLostIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await RunSeed(cancellationToken);

        var seededJob = await DeleteExportJob(cancellationToken);

        await RunSeed(cancellationToken);

        await using var scope = Provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<DataContext>();
        var exportJobs = await db.ExportJobs.IgnoreQueryFilters().ToListAsync(cancellationToken);

        exportJobs.Should().ContainSingle(job => job.PublicId == seededJob.PublicId && job.StorageKey != null);
    }

    [Fact]
    public async Task RunAsync_ShouldRefuse_WhenTheDatabaseIsNotLocal()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddNetptuneData(options => options.ConnectionString = RemoteConnectionString);
        services.AddNetptuneSeedData();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var runner = scope.ServiceProvider.GetRequiredService<SeedDataRunner>();
        var run = () => runner.RunAsync(TestContext.Current.CancellationToken);

        await run.Should().ThrowAsync<InvalidOperationException>().WithMessage("*db.example.com*");
    }

    private static string InactiveKeySuffix(DateTime updatedAt) => $":inactive:{updatedAt:O}";

    private async Task RunSeed(CancellationToken cancellationToken)
    {
        await using var scope = Provider.CreateAsyncScope();

        var runner = scope.ServiceProvider.GetRequiredService<SeedDataRunner>();

        await runner.RunAsync(cancellationToken);
    }

    private async Task<ExportJob> DeleteExportJob(CancellationToken cancellationToken)
    {
        await using var scope = Provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<DataContext>();
        var job = await db.ExportJobs.IgnoreQueryFilters().SingleAsync(cancellationToken);

        db.ExportJobs.Remove(job);

        await db.SaveChangesAsync(cancellationToken);

        return job;
    }

    private async Task<SeedCounts> CountRows(CancellationToken cancellationToken)
    {
        await using var scope = Provider.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<DataContext>();

        return new SeedCounts
        {
            Users = await db.Users.CountAsync(cancellationToken),
            Tasks = await db.ProjectTasks.IgnoreQueryFilters().CountAsync(cancellationToken),
            EventRecords = await db.EventRecords.CountAsync(cancellationToken),
            Notifications = await db.Notifications.IgnoreQueryFilters().CountAsync(cancellationToken),
            ActivityEntries = await db.ActivityEntries.IgnoreQueryFilters().CountAsync(cancellationToken),
            StreamHeads = await db.EventStreamHeads.CountAsync(cancellationToken),
            Relations = await db.ProjectTaskRelations.CountAsync(cancellationToken),
            ExportJobs = await db.ExportJobs.IgnoreQueryFilters().CountAsync(cancellationToken),
        };
    }
}
