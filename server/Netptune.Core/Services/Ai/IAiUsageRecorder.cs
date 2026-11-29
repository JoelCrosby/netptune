using Netptune.Core.Models.Ai;

namespace Netptune.Core.Services.Ai;

public interface IAiUsageRecorder
{
    Task Record(AiUsageOrigin origin, AiResolvedCredential credential, string model, AiUsage usage, CancellationToken cancellationToken);
}
