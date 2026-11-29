using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Netptune.SeedData;
using Netptune.Storage;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public class LocalStorageBootstrapTests
{
    [Theory]
    [InlineData("https://s3.eu-west-2.amazonaws.com")]
    [InlineData("https://s3.eu-west-2.on.aws")]
    [InlineData("http://rustfs.netptune.svc.cluster.local:9000")]
    [InlineData("http://10.0.0.12:9000")]
    public async Task RunAsync_ShouldRefuse_WhenTheServiceUrlIsNotLoopback(string serviceUrl)
    {
        var options = new S3StorageOptions
        {
            BucketName = "bucket",
            Region = "eu-west-2",
            AccessKeyId = "AKIAIOSFODNN7EXAMPLE",
            SecretAccessKey = "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY",
            ServiceUrl = serviceUrl,
        };
        using var bootstrap = new LocalStorageBootstrap(Options.Create(options), NullLogger<LocalStorageBootstrap>.Instance);

        var run = () => bootstrap.RunAsync(TestContext.Current.CancellationToken);

        await run.Should().ThrowAsync<InvalidOperationException>().WithMessage("Refusing to seed object storage*");
    }
}
