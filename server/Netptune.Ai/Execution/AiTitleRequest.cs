using Netptune.Core.Enums;

namespace Netptune.Ai.Execution;

public sealed record AiTitleRequest
{
    public AiProvider Provider { get; init; }

    public required string ApiKey { get; init; }

    public required string UserMessage { get; init; }

    public required string AssistantMessage { get; init; }

    public string? Language { get; init; }
}
