using Netptune.Core.Entities;
using Netptune.Core.Models.Ai;
using Netptune.Core.Services.Ai;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Ai;

public sealed class AiUsageRecorder : IAiUsageRecorder
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public AiUsageRecorder(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    public Task Record(
        AiUsageOrigin origin,
        AiResolvedCredential credential,
        string model,
        AiUsage usage,
        CancellationToken cancellationToken)
    {
        var record = new AiUsageRecord
        {
            WorkspaceId = origin.WorkspaceId,
            UserId = origin.UserId,
            Provider = credential.Provider,
            Model = model,
            Purpose = origin.Purpose,
            InputTokens = usage.InputTokens,
            OutputTokens = usage.OutputTokens,
            CacheReadTokens = usage.CacheReadTokens,
            CacheCreationTokens = usage.CacheCreationTokens,
            CreatedAt = DateTime.UtcNow,
        };

        return UnitOfWork.AiUsageRecords.AddAsync(record, cancellationToken);
    }
}
