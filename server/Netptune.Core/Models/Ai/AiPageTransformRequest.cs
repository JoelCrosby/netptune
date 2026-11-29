using Netptune.Core.Enums;

namespace Netptune.Core.Models.Ai;

public sealed record AiPageTransformRequest
{
    public required AiProvider Provider { get; init; }

    public required string ApiKey { get; init; }

    public required AiPageTransformAction Action { get; init; }

    public required string Text { get; init; }

    public string? Language { get; init; }

    public required string PageTitle { get; init; }
}
