using FluentAssertions;

using Netptune.SeedData;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public class SeedTargetGuardTests
{
    [Theory]
    [InlineData("Host=localhost;Port=5432;Database=netptune;Username=postgres")]
    [InlineData("Host=127.0.0.1;Port=55432;Database=netptune;Username=postgres")]
    [InlineData("Host=::1;Database=netptune;Username=postgres")]
    [InlineData("Host=/var/run/postgresql;Database=netptune;Username=postgres")]
    [InlineData("Host=localhost:5432,127.0.0.1:5433;Database=netptune;Username=postgres")]
    public void EnsureLocal_ShouldAllow_WhenEveryHostIsLocal(string connectionString)
    {
        var ensure = () => SeedTargetGuard.EnsureLocal(connectionString);

        ensure.Should().NotThrow();
    }

    [Theory]
    [InlineData("Host=postgres.netptune.svc.cluster.local;Database=netptune;Username=postgres")]
    [InlineData("Host=10.0.0.12;Database=netptune;Username=postgres")]
    [InlineData("Host=localhost,db.example.com;Database=netptune;Username=postgres")]
    [InlineData("Database=netptune;Username=postgres")]
    public void EnsureLocal_ShouldRefuse_WhenAnyHostIsRemoteOrMissing(string connectionString)
    {
        var ensure = () => SeedTargetGuard.EnsureLocal(connectionString);

        ensure.Should().Throw<InvalidOperationException>().WithMessage("Refusing to seed*");
    }

    [Theory]
    [InlineData("http://localhost:9400")]
    [InlineData("http://127.0.0.1:9000")]
    [InlineData("http://[::1]:9000")]
    public void EnsureLocalStorage_ShouldAllow_WhenTheServiceUrlIsLoopback(string serviceUrl)
    {
        var ensure = () => SeedTargetGuard.EnsureLocalStorage(serviceUrl);

        ensure.Should().NotThrow();
    }

    [Theory]
    [InlineData("https://s3.eu-west-2.amazonaws.com")]
    [InlineData("http://localhost.example.com:9000")]
    [InlineData("http://192.168.1.20:9000")]
    [InlineData("localhost:9000")]
    [InlineData("")]
    [InlineData(null)]
    public void EnsureLocalStorage_ShouldRefuse_WhenTheServiceUrlIsNotLoopback(string? serviceUrl)
    {
        var ensure = () => SeedTargetGuard.EnsureLocalStorage(serviceUrl);

        ensure.Should().Throw<InvalidOperationException>().WithMessage("Refusing to seed object storage*");
    }
}
