// ReSharper disable UnusedVariable

using Netptune.AppHost;

const string AzureDevOpsEnabledKey = "SourceControl__Providers__AzureDevOps__Enabled";

var builder = DistributedApplication.CreateBuilder(args);

var cache = builder
    .AddValkey("cache")
    .WithLifetime(ContainerLifetime.Persistent);

var postgres = builder
    .AddPostgres("postgres")
    .WithDataVolume()
    .WithDbGate(dbGate => dbGate.WithValkey(cache))

    .WithHostPort(5432)
    .WithExternalHttpEndpoints()
    .WithLifetime(ContainerLifetime.Persistent);

var postgresdb = postgres.AddDatabase("postgresdb", "netptune");

var nats = builder
    .AddNats("nats")
    .WithJetStream()
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent);

var meilisearch = builder
    .AddMeilisearch("meilisearch")
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent);

var storage = builder.AddObjectStorage("storage");

var seedData = builder.AddSeedData(postgresdb, storage);

var jobs = builder
    .AddNetptuneProject("jobs", "../Netptune.JobServer/Netptune.JobServer.csproj")
    .WaitForCompletion(seedData)
    .WithCache(cache)
    .WithPostgres(postgresdb)
    .WithNats(nats)
    .WithObjectStorage(storage)
    .WaitFor(meilisearch)
    .WithReference(meilisearch)
    .WithEnvironment(AzureDevOpsEnabledKey, "true");

var activity = builder
    .AddNetptuneProject("activity", "../Netptune.ActivityServer/Netptune.ActivityServer.csproj")
    .WaitForCompletion(seedData)
    .WithCache(cache)
    .WithPostgres(postgresdb)
    .WithNats(nats)
    .WithObjectStorage(storage);

var app = builder
    .AddNetptuneProject("app", "../Netptune.App/Netptune.App.csproj", ClusterParity.AppPort)
    .WaitForCompletion(seedData)
    .WithJobServer(jobs)
    .WithCache(cache)
    .WithPostgres(postgresdb)
    .WithNats(nats)
    .WithObjectStorage(storage)
    .WaitFor(meilisearch)
    .WithReference(meilisearch)
    .WithEnvironment(AzureDevOpsEnabledKey, "true")
    .WithExternalHttpEndpoints();

var api = builder
    .AddNetptuneProject("api", "../Netptune.Api/Netptune.Api.csproj", ClusterParity.ApiPort)
    .WaitForCompletion(seedData)
    .WithCache(cache)
    .WithPostgres(postgresdb)
    .WithNats(nats)
    .WaitFor(meilisearch)
    .WithReference(meilisearch)
    .WithExternalHttpEndpoints();

var client = builder.AddDevClient();

var website = builder.AddDevWebsite();

builder.AddClusterParity(new NetptuneResources
{
    Cache = cache,
    Postgres = postgres,
    PostgresDatabase = postgresdb,
    Nats = nats,
    Meilisearch = meilisearch,
    Storage = storage,
    Jobs = jobs,
    Activity = activity,
    App = app,
    Api = api,
});

builder.Build().Run();
