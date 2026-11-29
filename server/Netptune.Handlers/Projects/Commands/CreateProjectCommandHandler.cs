using Mediator;

using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Exceptions;
using Netptune.Core.Localization;
using Netptune.Core.Onboarding.Templates;
using Netptune.Core.Requests;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Services.Activity;
using Netptune.Core.Services.Onboarding;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Projects;

namespace Netptune.Handlers.Projects.Commands;

public sealed record CreateProjectCommand(AddProjectRequest Request) : IRequest<ClientResponse<ProjectViewModel>>;

public sealed class CreateProjectCommandHandler : IRequestHandler<CreateProjectCommand, ClientResponse<ProjectViewModel>>
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IIdentityService Identity;
    private readonly IActivityLogger Activity;
    private readonly IWorkspaceSetupTemplateApplicator TemplateApplicator;

    public CreateProjectCommandHandler(
        INetptuneUnitOfWork unitOfWork,
        IIdentityService identity,
        IActivityLogger activity,
        IWorkspaceSetupTemplateApplicator templateApplicator)
    {
        UnitOfWork = unitOfWork;
        Identity = identity;
        Activity = activity;
        TemplateApplicator = templateApplicator;
    }

    public async ValueTask<ClientResponse<ProjectViewModel>> Handle(CreateProjectCommand request, CancellationToken cancellationToken)
    {
        try
        {
            return await CreateProject(request, cancellationToken);
        }
        catch (UniqueConstraintException)
        {
            return ClientResponse<ProjectViewModel>.Failed(
                AppText.ErrorProjectConflictingNameAlreadyExistsWorkspace);
        }
    }

    private async Task<ClientResponse<ProjectViewModel>> CreateProject(
        CreateProjectCommand request,
        CancellationToken cancellationToken)
    {
        return await UnitOfWork.Transaction(async () =>
        {
            var workspaceKey = Identity.GetWorkspaceKey();
            var workspace = await UnitOfWork.Workspaces.GetBySlug(workspaceKey, cancellationToken: cancellationToken);

            if (workspace is null) return ClientResponse<ProjectViewModel>.NotFound;

            var user = await Identity.GetCurrentUser();
            var projectKey = await UnitOfWork.Projects.GenerateProjectKey(request.Request.Name, workspace.Id, cancellationToken);
            var template = WorkspaceSetupTemplateCatalog.Find(request.Request.TemplateKey);

            if (template is null)
            {
                var error = Localized.Format(AppText.ErrorUnknownSetupTemplate, request.Request.TemplateKey);

                return ClientResponse<ProjectViewModel>.Failed(error);
            }

            await UnitOfWork.Statuses.EnsureNewTaskStatus(workspace.Id, user.Id, cancellationToken);
            await UnitOfWork.CompleteAsync(cancellationToken);

            var defaultStatus = await ResolveDefaultStatus(request.Request.DefaultStatusId, workspace.Id, cancellationToken);

            if (defaultStatus is null)
            {
                return ClientResponse<ProjectViewModel>.Failed(AppText.ErrorDefaultTaskStatusNotFound);
            }

            var boardGroups = await TemplateApplicator.ResolveBoardGroupsAsync(
                template,
                workspace.Id,
                cancellationToken);

            var project = Project.Create(new()
            {
                Name = request.Request.Name,
                Description = request.Request.Description,
                Key = projectKey,
                UserId = user.Id,
                WorkspaceId = workspace.Id,
                RepositoryUrl = request.Request.RepositoryUrl,
                MetaInfo = request.Request.MetaInfo,
                DefaultStatusId = defaultStatus.Id,
                BoardGroups = boardGroups,
            });

            workspace.Projects.Add(project);

            await UnitOfWork.CompleteAsync(cancellationToken);

            var result = await UnitOfWork.Projects.GetProjectViewModel(project.Id, cancellationToken);

            if (result is null) return ClientResponse<ProjectViewModel>.Failed(AppText.ErrorProjectNotFound);

            Activity.Log(options =>
            {
                options.EntityId = project.Id;
                options.EntityType = EntityType.Project;
                options.Type = ActivityType.Create;
            });

            return result;
        });
    }

    private async Task<Status?> ResolveDefaultStatus(int? statusId, int workspaceId, CancellationToken cancellationToken)
    {
        if (statusId.HasValue)
        {
            var status = await UnitOfWork.Statuses.GetInWorkspace(statusId.Value, workspaceId, cancellationToken: cancellationToken);
            return status?.EntityType == EntityType.Task ? status : null;
        }

        return await UnitOfWork.Statuses.GetTaskStatusByKey(workspaceId, "new", cancellationToken)
               ?? await UnitOfWork.Statuses.GetFirstTaskStatus(workspaceId, cancellationToken);
    }
}
