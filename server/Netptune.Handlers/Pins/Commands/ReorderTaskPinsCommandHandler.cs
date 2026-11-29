using Mediator;

using Netptune.Core.Enums;
using Netptune.Core.Repositories;
using Netptune.Core.Requests;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Services.Pins;
using Netptune.Core.UnitOfWork;

namespace Netptune.Handlers.Pins.Commands;

public sealed record ReorderTaskPinsCommand(ReorderTaskPinsRequest Request) : IRequest<ClientResponse>;

public sealed class ReorderTaskPinsCommandHandler : IRequestHandler<ReorderTaskPinsCommand, ClientResponse>
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly ITaskPinRepository TaskPins;
    private readonly IIdentityService Identity;
    private readonly IPinsPermissions PinsPermissions;

    public ReorderTaskPinsCommandHandler(
        INetptuneUnitOfWork unitOfWork,
        ITaskPinRepository taskPins,
        IIdentityService identity,
        IPinsPermissions pinsPermissions)
    {
        UnitOfWork = unitOfWork;
        TaskPins = taskPins;
        Identity = identity;
        PinsPermissions = pinsPermissions;
    }

    public async ValueTask<ClientResponse> Handle(ReorderTaskPinsCommand request, CancellationToken cancellationToken)
    {
        var items = request.Request.Items;

        if (items.Count == 0)
        {
            return ClientResponse.Success;
        }

        var userId = Identity.TryGetCurrentUserId();

        if (userId is null)
        {
            return ClientResponse.Forbidden;
        }

        var workspaceId = await Identity.GetWorkspaceId();
        var ids = items.Select(item => item.Id).Distinct().ToList();
        var pins = await TaskPins.GetByIds(ids, workspaceId, cancellationToken);

        if (pins.Count != ids.Count)
        {
            return ClientResponse.NotFound;
        }

        var workspaceKey = Identity.TryGetWorkspaceKey();
        var rights = await PinsPermissions.GetWriteRights(userId, workspaceKey);
        var ownsEveryPersonalPin = pins.All(pin => pin.Scope != TaskPinScope.User || pin.CreatedByUserId == userId);
        var canWriteEveryScope = pins.All(pin => rights.For(pin.Scope));

        if (!ownsEveryPersonalPin || !canWriteEveryScope)
        {
            return ClientResponse.Forbidden;
        }

        var ordersById = items.ToDictionary(item => item.Id, item => item.SortOrder);

        foreach (var pin in pins)
        {
            pin.SortOrder = ordersById[pin.Id];
            pin.ModifiedByUserId = userId;
        }

        await UnitOfWork.CompleteAsync(cancellationToken);

        return ClientResponse.Success;
    }
}
