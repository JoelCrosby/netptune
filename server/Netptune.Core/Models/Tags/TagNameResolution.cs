namespace Netptune.Core.Models.Tags;

public sealed record TagNameResolution
{
    public List<int> Ids { get; init; } = [];

    public List<string> UnknownNames { get; init; } = [];

    public string? Error { get; init; }
}
