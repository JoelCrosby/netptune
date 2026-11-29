using Netptune.Core.Enums;
using Netptune.Core.Models.Ai;

namespace Netptune.Ai.Providers;

public interface IAiChatProvider
{
    AiProvider Provider { get; }

    string DefaultModel { get; }

    IAsyncEnumerable<AiProviderStreamEvent> Stream(AiChatRequest request, string apiKey, CancellationToken cancellationToken);
}
