namespace Netptune.Ai.Web;

public sealed record WebSearchHit
{
    public required string Title { get; init; }

    public required string Url { get; init; }

    public string? Snippet { get; init; }
}
