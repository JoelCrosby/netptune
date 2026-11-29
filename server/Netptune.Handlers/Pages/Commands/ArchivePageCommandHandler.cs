using Mediator;

using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Search;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Services.Activity;
using Netptune.Core.Services.Pages;
using Netptune.Core.UnitOfWork;

namespace Netptune.Handlers.Pages.Commands;

public sealed record ArchivePageCommand(int Id) : IRequest<ClientResponse>;

public sealed class ArchivePageCommandHandler : IRequestHandler<ArchivePageCommand, ClientResponse>
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IIdentityService Identity;
    private readonly IActivityLogger Activity;
    private readonly IEventPublisher EventPublisher;
    private readonly IPagePermissions PagePermissions;

    public ArchivePageCommandHandler(
        INetptuneUnitOfWork unitOfWork,
        IIdentityService identity,
        IActivityLogger activity,
        IEventPublisher eventPublisher,
        IPagePermissions pagePermissions)
    {
        UnitOfWork = unitOfWork;
        Identity = identity;
        Activity = activity;
        EventPublisher = eventPublisher;
        PagePermissions = pagePermissions;
    }

    public async ValueTask<ClientResponse> Handle(ArchivePageCommand request, CancellationToken cancellationToken)
    {
        var workspaceKey = Identity.GetWorkspaceKey();
        var workspaceId = await Identity.GetWorkspaceId();
        var userId = Identity.GetCurrentUserId();
        var page = await UnitOfWork.Pages.GetLiveInWorkspace(request.Id, workspaceId, true, cancellationToken);

        if (page is null)
        {
            return ClientResponse.NotFound;
        }

        var rights = await PagePermissions.GetArchiveRights(userId, workspaceKey);
        var isOwnPage = page.CreatedByUserId == userId;
        var mayArchiveRoot = rights.Any || (rights.Own && isOwnPage);

        if (!mayArchiveRoot)
        {
            return ClientResponse.Forbidden;
        }

        var subtreeIds = await UnitOfWork.Pages.GetSubtreeIds(page.Id, workspaceId, false, cancellationToken);

        if (!rights.Any)
        {
            var holdsOthersPages = await UnitOfWork.Pages.AnyCreatedByOthers(subtreeIds, userId, cancellationToken);

            if (holdsOthersPages)
            {
                return ClientResponse.Failed(AppText.ErrorPagesInsideCreatedOtherPeopleOnlyThey);
            }
        }

        await UnitOfWork.Pages.SoftDelete(subtreeIds, userId, cancellationToken);
        await EventPublisher.RemovePages(subtreeIds, workspaceKey);

        Activity.Log(options =>
        {
            options.EntityId = page.Id;
            options.EntityType = EntityType.Page;
            options.Type = ActivityType.Delete;
        });

        return ClientResponse.Success;
    }
}
