using Mediator;

using Netptune.Core.Enums;
using Netptune.Core.Requests;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Services.Activity;
using Netptune.Core.Services.Workspaces;
using Netptune.Core.ViewModels.Workspace;

namespace Netptune.Handlers.Workspaces.Commands;

public sealed record CreateWorkspaceCommand(AddWorkspaceRequest Request) : IRequest<ClientResponse<WorkspaceViewModel>>;

public sealed class CreateWorkspaceCommandHandler : IRequestHandler<CreateWorkspaceCommand, ClientResponse<WorkspaceViewModel>>
{
    private readonly IIdentityService Identity;
    private readonly IActivityLogger Activity;
    private readonly IWorkspaceFactory WorkspaceFactory;

    public CreateWorkspaceCommandHandler(
        IIdentityService identity,
        IActivityLogger activity,
        IWorkspaceFactory workspaceFactory)
    {
        Identity = identity;
        Activity = activity;
        WorkspaceFactory = workspaceFactory;
    }

    public async ValueTask<ClientResponse<WorkspaceViewModel>> Handle(CreateWorkspaceCommand request, CancellationToken cancellationToken)
    {
        var user = await Identity.GetCurrentUser();
        var result = await WorkspaceFactory.CreateAsync(request.Request, user, cancellationToken);

        if (result.IsSuccess && result.Payload is { } workspace)
        {
            Activity.Log(options =>
            {
                options.EntityId = workspace.Id;
                options.WorkspaceId = workspace.Id;
                options.EntityType = EntityType.Workspace;
                options.Type = ActivityType.Create;
            });
        }

        return result;
    }
}
