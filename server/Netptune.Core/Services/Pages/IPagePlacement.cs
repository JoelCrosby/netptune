using Netptune.Core.Models.Pages;

namespace Netptune.Core.Services.Pages;

public interface IPagePlacement
{
    Task<PagePlacementResult> Resolve(PagePlacementRequest request, CancellationToken cancellationToken);
}
