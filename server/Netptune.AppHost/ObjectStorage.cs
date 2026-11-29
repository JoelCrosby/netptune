namespace Netptune.AppHost;

public sealed record ObjectStorage(
    IResourceBuilder<ContainerResource> Server,
    IResourceBuilder<ParameterResource> AccessKey,
    IResourceBuilder<ParameterResource> SecretKey);
