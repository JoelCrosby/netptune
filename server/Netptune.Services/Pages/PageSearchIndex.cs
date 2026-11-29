using Netptune.Core.Models.Pages;
using Netptune.Core.Models.Search;
using Netptune.Core.Services.Activity;
using Netptune.Core.Services.Pages;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Pages;

public sealed class PageSearchIndex : IPageSearchIndex
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IEventPublisher Publisher;

    public PageSearchIndex(INetptuneUnitOfWork unitOfWork, IEventPublisher publisher)
    {
        UnitOfWork = unitOfWork;
        Publisher = publisher;
    }

    public Task IndexAfterSave(PageIndexScope scope, bool renamed, CancellationToken cancellationToken)
    {
        if (renamed)
        {
            return IndexSubtree(scope, cancellationToken);
        }

        return Publisher.IndexPages([scope.PageId], scope.WorkspaceKey);
    }

    public async Task IndexSubtree(PageIndexScope scope, CancellationToken cancellationToken)
    {
        var subtreeIds = await UnitOfWork.Pages.GetSubtreeIds(
            scope.PageId,
            scope.WorkspaceId,
            false,
            cancellationToken);

        await Publisher.IndexPages(subtreeIds, scope.WorkspaceKey);
    }
}
