using Netptune.Core.Localization;
using Netptune.Core.Models.Pages;
using Netptune.Core.Services.Pages;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Pages;

public sealed class PagePlacement : IPagePlacement
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public PagePlacement(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    public async Task<PagePlacementResult> Resolve(PagePlacementRequest request, CancellationToken cancellationToken)
    {
        if (request.ParentId is { } parentId)
        {
            var parent = await UnitOfWork.Pages.GetLiveInWorkspace(parentId, request.WorkspaceId, true, cancellationToken);

            return parent is null
                ? new PagePlacementResult(null, null, AppText.ErrorParentPageDoesNotExist)
                : new PagePlacementResult(parent, parent.ProjectId, null);
        }

        if (request.ProjectId is not { } projectId)
        {
            return new PagePlacementResult(null, null, null);
        }

        var project = await UnitOfWork.Projects.GetAsync(projectId, true, cancellationToken);
        var isLiveProject = project is not null && project.WorkspaceId == request.WorkspaceId && !project.IsDeleted;

        return isLiveProject
            ? new PagePlacementResult(null, projectId, null)
            : new PagePlacementResult(null, null, AppText.ErrorProjectDoesNotExist);
    }
}
