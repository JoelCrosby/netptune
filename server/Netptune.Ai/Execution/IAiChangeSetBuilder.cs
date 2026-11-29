using Netptune.Core.Models.Ai;

namespace Netptune.Ai.Execution;

public interface IAiChangeSetBuilder
{
    IReadOnlyList<AiChangeDraft> Changes { get; }

    string CreateRefKey();

    void Add(AiChangeDraft draft);
}
