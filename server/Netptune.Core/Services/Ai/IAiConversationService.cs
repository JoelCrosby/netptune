using Netptune.Core.Models.Ai;
using Netptune.Core.Requests.Ai;

namespace Netptune.Core.Services.Ai;

public interface IAiConversationService
{
    IAsyncEnumerable<AiStreamEvent> SendMessage(AiSendMessageRequest request, CancellationToken cancellationToken);
}
