using Aspire.Hosting.Dotnet;
using Aspire.Hosting.JavaScript;

namespace Netptune.AppHost;

public static class ClusterParityExtensions
{
    private const long Mebibyte = 1024 * 1024;

    // Matches serve.options.port in client/angular.json.
    private const int DevClientPort = 6400;

    extension(IDistributedApplicationBuilder builder)
    {
        // The launch profiles pin Development and the dev ports, so cluster-parity services skip them and
        // declare their own endpoint instead.
        public IResourceBuilder<DotnetProjectResource> AddNetptuneProject(string name, string projectPath, int? clusterPort = null)
        {
            var clusterParity = ClusterParity.IsEnabled(builder);

            if (!clusterParity)
            {
                return builder.AddDotnetProject(name, projectPath);
            }

            var project = builder.AddDotnetProject(name, projectPath, options => options.ExcludeLaunchProfile = true);

            if (clusterPort is { } port)
            {
                return project.WithHttpEndpoint(port: port, isProxied: false);
            }

            return project.WithHttpEndpoint();
        }

        // Cluster parity starts from an empty database like the cluster does, but its storage server still
        // needs the buckets, so seed-data runs there with only that step.
        public IResourceBuilder<DotnetProjectResource> AddSeedData(IResourceBuilder<PostgresDatabaseResource> database, ObjectStorage storage)
        {
            var clusterParity = ClusterParity.IsEnabled(builder);

            var seedData = builder
                .AddDotnetProject("seed-data", "../Netptune.SeedData/Netptune.SeedData.csproj")
                .WithObjectStorage(storage);

            if (clusterParity)
            {
                return seedData
                    .WithArgs("--storage-only")
                    .WithParentRelationship(storage.Server);
            }

            return seedData
                .WithPostgres(database)
                .WithParentRelationship(database);
        }

        // Cluster parity serves the built client behind the edge instead.
        public IResourceBuilder<JavaScriptAppResource>? AddDevClient()
        {
            var clusterParity = ClusterParity.IsEnabled(builder);

            if (clusterParity)
            {
                return null;
            }

            return builder
                .AddJavaScriptApp("client", "../../client", "start")
                .WithPnpm()
                .WithHttpEndpoint(port: DevClientPort, isProxied: false)
                .WithExternalHttpEndpoints();
        }

        // Cluster parity serves the built website behind the edge instead.
        public IResourceBuilder<ViteAppResource>? AddDevWebsite()
        {
            var clusterParity = ClusterParity.IsEnabled(builder);

            if (clusterParity)
            {
                return null;
            }

            return builder
                .AddViteApp("website", "../../website")
                .WithPnpm()
                .WithExternalHttpEndpoints();
        }
    }

    extension(IResourceBuilder<DotnetProjectResource> builder)
    {
        // A pod's memory limit caps the GC heap at 75% of it. A host process has no cgroup for the runtime
        // to read, so the cap is set explicitly to make memory regressions fail the same way.
        public IResourceBuilder<DotnetProjectResource> WithProductionRuntime(int memoryLimitMebibytes)
        {
            var heapHardLimit = memoryLimitMebibytes * Mebibyte * 3 / 4;
            var heapHardLimitHex = $"0x{heapHardLimit:X}";

            return builder
                .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Production")
                .WithEnvironment("DOTNET_ENVIRONMENT", "Production")
                .WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true")
                .WithEnvironment("OTEL_DOTNET_EXPERIMENTAL_OTLP_RETRY", "in_memory")
                .WithEnvironment("DOTNET_GCHeapHardLimit", heapHardLimitHex);
        }

        public IResourceBuilder<DotnetProjectResource> WithServerConfig(IResourceBuilder<ParameterResource> edgeSecret)
        {
            return builder
                .WithEnvironment("TrustedProxies__EdgeAuthorizationHeader", ClusterParity.EdgeAuthorizationHeader)
                .WithEnvironment("TrustedProxies__EdgeAuthorizationSecret", edgeSecret)
                .WithEnvironment("Turnstile__SecretKey", ClusterParity.TurnstileTestSecretKey);
        }

        public IResourceBuilder<DotnetProjectResource> WithTrustedProxies()
        {
            return builder.WithEnvironment(context =>
            {
                context.EnvironmentVariables["TrustedProxies__ClientAddressHeader"] = ClusterParity.ClientAddressHeader;

                for (var index = 0; index < ClusterParity.TrustedNetworks.Length; index++)
                {
                    var network = ClusterParity.TrustedNetworks[index];

                    context.EnvironmentVariables[$"TrustedProxies__Networks__{index}"] = network;
                }
            });
        }

        public IResourceBuilder<DotnetProjectResource> WithClientOrigin()
        {
            return builder.WithEnvironment("Origin", $"{ClusterParity.AppOrigin}/");
        }
    }

    extension<T>(IResourceBuilder<T> builder) where T : ContainerResource
    {
        // Runtime args are left out of the hash Aspire uses to decide whether a persistent container needs
        // recreating, so the limit is mirrored into the environment, which is part of it.
        public IResourceBuilder<T> WithMemoryLimit(int memoryLimitMebibytes)
        {
            var memoryLimit = $"{memoryLimitMebibytes}m";

            return builder
                .WithContainerRuntimeArgs($"--memory={memoryLimit}")
                .WithEnvironment("NETPTUNE_MEMORY_LIMIT", memoryLimit);
        }
    }

    extension(IResourceBuilder<ValkeyResource> builder)
    {
        // Valkey's arguments are a single `sh -c` script, so the flags cannot be appended and the whole
        // command is replaced. volatile-lru spares the DataProtection key ring, which is stored without a TTL.
        public IResourceBuilder<ValkeyResource> WithProductionMemoryPolicy(string maxMemory)
        {
            return builder.WithArgs(context =>
            {
                context.Args.Clear();
                context.Args.Add("-c");
                context.Args.Add(
                    "valkey-server --requirepass $VALKEY_PASSWORD --dir /data --appendonly yes " +
                    $"--maxmemory {maxMemory} --maxmemory-policy volatile-lru");
            });
        }
    }
}
