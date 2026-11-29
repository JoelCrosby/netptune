using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Netptune.Core.Models.Activity;

namespace Netptune.Activity.Services;

public sealed class ActivityMergeWindowJob : BackgroundService
{
    private readonly IServiceScopeFactory ScopeFactory;
    private readonly ActivityMergeOptions Merge;
    private readonly ILogger<ActivityMergeWindowJob> Logger;

    public ActivityMergeWindowJob(
        IServiceScopeFactory scopeFactory,
        IOptions<ActivityMergeOptions> merge,
        ILogger<ActivityMergeWindowJob> logger)
    {
        ScopeFactory = scopeFactory;
        Merge = merge.Value;
        Logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.LogError(ex, "ActivityMergeWindowJob failed");
            }

            await Task.Delay(Merge.SweepInterval, stoppingToken);
        }
    }

    internal async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        using var scope = ScopeFactory.CreateScope();

        var sweeper = scope.ServiceProvider.GetRequiredService<ActivityMergeSweeper>();
        var sweptCount = await sweeper.SweepAsync(cancellationToken);

        return sweptCount;
    }
}
