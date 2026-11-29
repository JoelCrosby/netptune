namespace Netptune.Transfer.Requests;

public sealed record ImportDestination
{
    public string RecordType { get; init; } = EntityRefTypes.Task;

    public string? ProjectKey { get; init; }

    public string? BoardIdentifier { get; init; }
}
