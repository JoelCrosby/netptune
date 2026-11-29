using Mediator;

using Netptune.Core.Models.Pins;
using Netptune.Core.Repositories;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Services.Pins;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Pins;

namespace Netptune.Handlers.Pins.Queries;

public sealed record GetBoardPinsQuery(int BoardId) : IRequest<ClientResponse<List<PinnedTaskViewModel>>>;

public sealed class GetBoardPinsQueryHandler : IRequestHandler<GetBoardPinsQuery, ClientResponse<List<PinnedTaskViewModel>>>
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly ITaskPinRepository TaskPins;
    private readonly IIdentityService Identity;
    private readonly IPinsPermissions PinsPermissions;
    private readonly IPinnedTaskProjection PinnedTaskProjection;

    public GetBoardPinsQueryHandler(
        INetptuneUnitOfWork unitOfWork,
        ITaskPinRepository taskPins,
        IIdentityService identity,
        IPinsPermissions pinsPermissions,
        IPinnedTaskProjection pinnedTaskProjection)
    {
        UnitOfWork = unitOfWork;
        TaskPins = taskPins;
        Identity = identity;
        PinsPermissions = pinsPermissions;
        PinnedTaskProjection = pinnedTaskProjection;
    }

    public async ValueTask<ClientResponse<List<PinnedTaskViewModel>>> Handle(GetBoardPinsQuery request, CancellationToken cancellationToken)
    {
        var workspaceId = await Identity.GetWorkspaceId();
        var board = await UnitOfWork.Boards.GetInWorkspace(request.BoardId, workspaceId, true, cancellationToken);

        if (board is null || board.IsDeleted)
        {
            return ClientResponse<List<PinnedTaskViewModel>>.NotFound;
        }

        var userId = Identity.TryGetCurrentUserId();
        var workspaceKey = Identity.TryGetWorkspaceKey();
        var rights = await PinsPermissions.GetWriteRights(userId, workspaceKey);
        var pins = await TaskPins.GetForBoard(board.Id, board.ProjectId, workspaceId, userId, cancellationToken);
        var scope = new PinProjectionScope
        {
            WorkspaceId = workspaceId,
            UserId = userId,
            Rights = rights,
        };
        var pinnedTasks = await PinnedTaskProjection.Build(pins, scope, cancellationToken);

        return ClientResponse<List<PinnedTaskViewModel>>.Success(pinnedTasks);
    }
}
