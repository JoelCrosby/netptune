using Microsoft.Extensions.DependencyInjection;

using Netptune.Core.Services;
using Netptune.Export;
using Netptune.SeedData;
using Netptune.Transfer.Repositories;

using NSubstitute;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public sealed class SeedDataWithStorageFixture : IAsyncLifetime
{
    public InMemorySeedStorage Storage { get; } = new();

    public SeedContext Context { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Context = await SeedDataHarness.Run(DateTime.UtcNow, services =>
        {
            services.AddSingleton<IStorageService>(Storage);
            services.AddSingleton(Substitute.For<IArchiveRepository>());
            services.AddSingleton<ITransferRepository, InMemorySeedTransferRepository>();
            services.AddNetptuneExport();
            services.AddNetptuneSeedFiles();
        }, TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
