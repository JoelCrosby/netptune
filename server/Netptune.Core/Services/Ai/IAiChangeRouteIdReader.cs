using Netptune.Core.Entities;
using Netptune.Core.ViewModels.Ai;

namespace Netptune.Core.Services.Ai;

public interface IAiChangeRouteIdReader
{
    Task<AiChangeRouteIds> Read(IReadOnlyCollection<AiProposedChange> changes, CancellationToken cancellationToken);
}
