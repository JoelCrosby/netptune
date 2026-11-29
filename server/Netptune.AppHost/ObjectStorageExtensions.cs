using Aspire.Hosting.Utils;

namespace Netptune.AppHost;

public static class ObjectStorageExtensions
{
    // Fixed because upload URLs, avatars included, are stored with the host port, and browsers load them from it.
    private const int S3Port = 9400;
    private const int ConsolePort = 9401;
    private const string S3EndpointName = "http";
    private const string BucketName = "netptune-local";
    private const string AuditArchiveBucketName = "netptune-local-audit";
    private const string Region = "eu-west-2";

    public static readonly string BrowserOrigin = $"http://localhost:{S3Port}";

    extension(IDistributedApplicationBuilder builder)
    {
        public ObjectStorage AddObjectStorage(string name)
        {
            var accessKey = builder.AddParameter(
                $"{name}-access-key",
                new GenerateParameterDefault { MinLength = 20, Special = false },
                secret: true,
                persist: true);

            var secretKey = builder.AddParameter(
                $"{name}-secret-key",
                new GenerateParameterDefault { MinLength = 40, Special = false },
                secret: true,
                persist: true);

            var server = builder
                .AddContainer(name, "rustfs/rustfs", "1.0.5")
                .WithImageRegistry("docker.io")
                .WithHttpEndpoint(port: S3Port, targetPort: 9000, name: S3EndpointName)
                .WithHttpEndpoint(port: ConsolePort, targetPort: 9001, name: "console")
                .WithEnvironment("RUSTFS_ACCESS_KEY", accessKey)
                .WithEnvironment("RUSTFS_SECRET_KEY", secretKey)
                .WithEnvironment("RUSTFS_CONSOLE_ENABLE", "true")
                .WithHttpHealthCheck("/health", endpointName: S3EndpointName)
                .WithLifetime(ContainerLifetime.Persistent);

            var volumeName = VolumeNameGenerator.Generate(server, "data");

            server.WithVolume(volumeName, "/data");

            return new ObjectStorage(server, accessKey, secretKey);
        }
    }

    extension<T>(IResourceBuilder<T> builder) where T : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        // Aspire applies these over the environment the AppHost was started with, so the developer's own
        // Storage__S3__* settings, which name the production bucket, never reach a local process.
        public IResourceBuilder<T> WithObjectStorage(ObjectStorage storage)
        {
            var endpoint = storage.Server.GetEndpoint(S3EndpointName);

            return builder
                .WaitFor(storage.Server)
                .WithEnvironment("Storage__S3__ServiceUrl", endpoint)
                .WithEnvironment("Storage__S3__ForcePathStyle", "true")
                .WithEnvironment("Storage__S3__BucketName", BucketName)
                .WithEnvironment("Storage__S3__AuditArchiveBucketName", AuditArchiveBucketName)
                .WithEnvironment("Storage__S3__Region", Region)
                .WithEnvironment("Storage__S3__AccessKeyId", storage.AccessKey)
                .WithEnvironment("Storage__S3__SecretAccessKey", storage.SecretKey)
                .WithEnvironment("Storage__S3__CloudFront__BaseUrl", string.Empty);
        }
    }
}
