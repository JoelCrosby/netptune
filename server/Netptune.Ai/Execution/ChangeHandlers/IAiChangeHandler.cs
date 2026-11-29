using Netptune.Core.Models.Ai;

namespace Netptune.Ai.Execution.ChangeHandlers;

public interface IAiChangeHandler
{
    string ToolName { get; }

    Task<AiAppliedChangeResult> Apply(AiChangeApplyContext context, CancellationToken cancellationToken);
}
