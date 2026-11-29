using Netptune.Core.Entities;

namespace Netptune.Ai.Execution.ChangeHandlers;

public sealed record AiChangeUndoContext
{
    public required AiProposedChange Change { get; init; }
}
