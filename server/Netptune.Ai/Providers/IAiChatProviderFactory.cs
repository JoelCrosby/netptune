using Netptune.Core.Enums;

namespace Netptune.Ai.Providers;

public interface IAiChatProviderFactory
{
    IAiChatProvider Resolve(AiProvider provider);
}
