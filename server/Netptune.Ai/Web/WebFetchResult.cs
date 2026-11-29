namespace Netptune.Ai.Web;

public sealed record WebFetchResult
{
    public required bool IsSuccess { get; init; }

    public string? Error { get; init; }

    public string? FinalUrl { get; init; }

    public string? Title { get; init; }

    public string? ContentType { get; init; }

    public string Content { get; init; } = string.Empty;

    public bool IsTruncated { get; init; }

    public static WebFetchResult Failed(string error)
    {
        return new WebFetchResult { IsSuccess = false, Error = error };
    }
}
