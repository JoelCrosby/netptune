using Netptune.Core.Models.Ai;

namespace Netptune.Ai.Execution;

public sealed record AiTitleResult
{
    public string? Title { get; init; }

    public AiUsage Usage { get; init; } = new();
}
