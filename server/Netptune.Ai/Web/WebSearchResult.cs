namespace Netptune.Ai.Web;

public sealed record WebSearchResult
{
    public required bool IsSuccess { get; init; }

    public string? Error { get; init; }

    public IReadOnlyList<WebSearchHit> Hits { get; init; } = [];

    public static WebSearchResult Failed(string error)
    {
        return new WebSearchResult { IsSuccess = false, Error = error };
    }
}
