using Mediator;

using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Meta;
using Netptune.Core.Onboarding.Templates;
using Netptune.Core.Requests;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Services.Activity;
using Netptune.Core.Services.Onboarding;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Boards;

namespace Netptune.Handlers.Boards.Commands;

public sealed record CreateBoardCommand(AddBoardRequest Request, bool SeedDefaultGroups = true) : IRequest<ClientResponse<BoardViewModel>>;

public sealed class CreateBoardCommandHandler : IRequestHandler<CreateBoardCommand, ClientResponse<BoardViewModel>>
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IActivityLogger Activity;
    private readonly IIdentityService Identity;
    private readonly IWorkspaceSetupTemplateApplicator TemplateApplicator;

    public CreateBoardCommandHandler(
        INetptuneUnitOfWork unitOfWork,
        IActivityLogger activity,
        IIdentityService identity,
        IWorkspaceSetupTemplateApplicator templateApplicator)
    {
        UnitOfWork = unitOfWork;
        Activity = activity;
        Identity = identity;
        TemplateApplicator = templateApplicator;
    }

    public async ValueTask<ClientResponse<BoardViewModel>> Handle(CreateBoardCommand request, CancellationToken cancellationToken)
    {
        var req = request.Request;

        if (!req.ProjectId.HasValue)
        {
            throw new Exception($"{nameof(req.ProjectId)} is required");
        }

        var currentWorkspaceId = await Identity.GetWorkspaceId();
        var project = await UnitOfWork.Projects.GetInWorkspace(req.ProjectId.Value, currentWorkspaceId, true, cancellationToken);

        if (project is null) return ClientResponse<BoardViewModel>.NotFound;

        var workspaceId = project.WorkspaceId;
        var template = WorkspaceSetupTemplateCatalog.Find(req.TemplateKey);

        if (template is null)
        {
            var error = Localized.Format(AppText.ErrorUnknownSetupTemplate, req.TemplateKey);

            return ClientResponse<BoardViewModel>.Failed(error);
        }

        var board = new Board
        {
            Name = req.Name,
            Identifier = req.Identifier.ToUrlSlug(),
            ProjectId = req.ProjectId.Value,
            MetaInfo = req.Meta ?? new BoardMeta(),
            WorkspaceId = workspaceId,
        };

        var groups = request.SeedDefaultGroups
            ? await TemplateApplicator.ResolveBoardGroupsAsync(template, workspaceId, cancellationToken)
            : [];

        foreach (var group in groups)
        {
            board.BoardGroups.Add(new()
            {
                Name = group.Name,
                SortOrder = group.SortOrder,
                WorkspaceId = workspaceId,
                StatusId = group.StatusId,
            });
        }

        var result = await UnitOfWork.Boards.AddAsync(board, cancellationToken);

        await UnitOfWork.CompleteAsync(cancellationToken);

        Activity.Log(options =>
        {
            options.EntityId = result.Id;
            options.EntityType = EntityType.Board;
            options.Type = ActivityType.Create;
        });

        return result.ToViewModel();
    }
}
