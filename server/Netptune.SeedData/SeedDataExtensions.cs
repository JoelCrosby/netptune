using Microsoft.Extensions.DependencyInjection.Extensions;

using Netptune.Automation.Actions;
using Netptune.Core.Repositories.Common;
using Netptune.Export;
using Netptune.Repositories;
using Netptune.Repositories.ConnectionFactories;
using Netptune.Transfer.Repositories;

namespace Netptune.SeedData;

public static class SeedDataExtensions
{
    public static IServiceCollection AddNetptuneSeedData(this IServiceCollection services)
    {
        services.AddLogging();
        services.TryAddSingleton(TimeProvider.System);
        services.AddNetptuneAutomationActions();
        services.AddSeeders(SeedPlan.AllSteps.Where(step => !step.NeedsStorage));
        services.AddScoped<ISeedSqlExecutor, SeedSqlExecutor>();
        services.AddScoped<SeedDataRunner>();

        return services;
    }

    // Needs an IStorageService, so only registered when local object storage is configured. Without it every
    // other seeder still runs and users keep their placeholder avatars.
    public static IServiceCollection AddNetptuneSeedFiles(this IServiceCollection services)
    {
        services.AddSeeders(SeedPlan.AllSteps.Where(step => step.NeedsStorage));

        return services;
    }

    public static IServiceCollection AddNetptuneSeedExport(this IServiceCollection services, string connectionString)
    {
        services.AddScoped<IDbConnectionFactory>(_ => new NetptuneConnectionFactory(connectionString));
        services.AddScoped<ITransferRepository, TransferRepository>();
        services.AddScoped<IArchiveRepository, ArchiveRepository>();
        services.AddNetptuneExport();

        return services;
    }

    private static void AddSeeders(this IServiceCollection services, IEnumerable<SeedStep> steps)
    {
        var seederTypes = steps.Where(step => !step.IsSavePoint).Select(step => step.SeederType!);

        foreach (var seederType in seederTypes)
        {
            services.AddScoped(typeof(ISeeder), seederType);
        }
    }
}
