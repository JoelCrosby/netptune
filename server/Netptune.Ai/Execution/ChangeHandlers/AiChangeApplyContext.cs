using Netptune.Core.Entities;

namespace Netptune.Ai.Execution.ChangeHandlers;

public sealed record AiChangeApplyContext
{
    public required AiProposedChange Change { get; init; }

    public required IReadOnlyDictionary<string, int> ResolvedRefs { get; init; }

    public IReadOnlyList<AiProposedChange> Batch { get; init; } = [];
}
