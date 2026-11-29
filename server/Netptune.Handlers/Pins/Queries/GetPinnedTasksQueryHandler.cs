using Mediator;

using Netptune.Core.Models.Pins;
using Netptune.Core.Repositories;
using Netptune.Core.Services;
using Netptune.Core.Services.Pins;
using Netptune.Core.ViewModels.Pins;

namespace Netptune.Handlers.Pins.Queries;

public sealed record GetPinnedTasksQuery : IRequest<List<PinnedTaskViewModel>>;

public sealed class GetPinnedTasksQueryHandler : IRequestHandler<GetPinnedTasksQuery, List<PinnedTaskViewModel>>
{
    private readonly ITaskPinRepository TaskPins;
    private readonly IIdentityService Identity;
    private readonly IPinsPermissions PinsPermissions;
    private readonly IPinnedTaskProjection PinnedTaskProjection;

    public GetPinnedTasksQueryHandler(
        ITaskPinRepository taskPins,
        IIdentityService identity,
        IPinsPermissions pinsPermissions,
        IPinnedTaskProjection pinnedTaskProjection)
    {
        TaskPins = taskPins;
        Identity = identity;
        PinsPermissions = pinsPermissions;
        PinnedTaskProjection = pinnedTaskProjection;
    }

    public async ValueTask<List<PinnedTaskViewModel>> Handle(GetPinnedTasksQuery request, CancellationToken cancellationToken)
    {
        var workspaceId = await Identity.GetWorkspaceId();

        var userId = Identity.TryGetCurrentUserId();
        var workspaceKey = Identity.TryGetWorkspaceKey();
        var rights = await PinsPermissions.GetWriteRights(userId, workspaceKey);
        var pins = await TaskPins.GetVisibleInWorkspace(workspaceId, userId, cancellationToken);
        var scope = new PinProjectionScope
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            Rights = rights,
        };

        return await PinnedTaskProjection.Build(pins, scope, cancellationToken);
    }
}
