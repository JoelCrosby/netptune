using Netptune.Core.Models.Ai;

namespace Netptune.Ai.Execution;

public interface IAiQuestionSink
{
    AiQuestion? Pending { get; }

    void Ask(AiQuestion question);
}
