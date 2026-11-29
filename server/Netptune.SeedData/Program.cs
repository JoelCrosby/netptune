using Netptune.Core.Extensions;
using Netptune.Data.Configuration;
using Netptune.SeedData;
using Netptune.ServiceDefaults;
using Netptune.Storage;

const string StorageOnlyArgument = "--storage-only";

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var storageOnly = args.Contains(StorageOnlyArgument);
var storageServiceUrl = builder.Configuration[$"{S3StorageOptions.SectionName}:{nameof(S3StorageOptions.ServiceUrl)}"];
var usesLocalStorage = !string.IsNullOrWhiteSpace(storageServiceUrl);

if (usesLocalStorage)
{
    SeedTargetGuard.EnsureLocalStorage(storageServiceUrl);

    builder.Services.AddS3StorageService();
    builder.Services.AddSingleton<LocalStorageBootstrap>();
}

if (!storageOnly)
{
    var connectionString = builder.Configuration.GetNetptuneConnectionString("netptune");

    builder.Services.AddNetptuneData(options =>
    {
        options.ConnectionString = connectionString;
        options.EnsureCreatedOnStartup = false;
    });

    builder.Services.AddNetptuneSeedData();

    if (usesLocalStorage)
    {
        builder.Services.AddNetptuneSeedFiles();
        builder.Services.AddNetptuneSeedExport(connectionString);
    }
}

using var host = builder.Build();

await host.StartAsync();

var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();

if (usesLocalStorage)
{
    var storageBootstrap = host.Services.GetRequiredService<LocalStorageBootstrap>();

    await storageBootstrap.RunAsync(lifetime.ApplicationStopping);
}

if (!storageOnly)
{
    using var scope = host.Services.CreateScope();

    var seeder = scope.ServiceProvider.GetRequiredService<SeedDataRunner>();

    await seeder.RunAsync(lifetime.ApplicationStopping);
}

await host.StopAsync();
