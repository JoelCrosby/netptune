namespace Netptune.Core.Requests;

public sealed record UpsertCommandPaletteRecentItemRequest
{
    public required string Type { get; init; }

    public string? EntityId { get; init; }

    public required string Title { get; init; }

    public required string Url { get; init; }
}
