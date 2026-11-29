using Netptune.SeedData;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public sealed class SeedDataFixture : IAsyncLifetime
{
    public SeedContext Context { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Context = await SeedDataHarness.Run(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
