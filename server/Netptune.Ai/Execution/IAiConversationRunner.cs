using Netptune.Core.Models.Ai;

namespace Netptune.Ai.Execution;

public interface IAiConversationRunner
{
    IAsyncEnumerable<AiStreamEvent> Run(AiRunContext context, CancellationToken cancellationToken);
}
