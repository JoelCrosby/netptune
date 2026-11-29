using Microsoft.Extensions.Options;

using Netptune.Core.Authorization;
using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Localization;
using Netptune.Core.Models.Options;
using Netptune.Core.Onboarding.Templates;
using Netptune.Core.Requests;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services.Onboarding;
using Netptune.Core.Services.Workspaces;
using Netptune.Core.Storage;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Workspace;

namespace Netptune.Services.Workspaces;

public sealed class WorkspaceFactory : IWorkspaceFactory
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IWorkspaceSetupTemplateApplicator TemplateApplicator;
    private readonly WorkspaceStorageOptions StorageOptions;

    public WorkspaceFactory(
        INetptuneUnitOfWork unitOfWork,
        IWorkspaceSetupTemplateApplicator templateApplicator,
        IOptions<WorkspaceStorageOptions> storageOptions)
    {
        UnitOfWork = unitOfWork;
        TemplateApplicator = templateApplicator;
        StorageOptions = storageOptions.Value;
    }

    public Task<ClientResponse<WorkspaceViewModel>> CreateAsync(
        AddWorkspaceRequest request,
        AppUser user,
        CancellationToken cancellationToken = default)
    {
        return UnitOfWork.Transaction(async () =>
        {
            var template = WorkspaceSetupTemplateCatalog.Find(request.TemplateKey);

            if (template is null)
            {
                return ClientResponse<WorkspaceViewModel>.Failed(AppText.ErrorSetupTemplateNotFound);
            }

            var entity = new Workspace
            {
                Name = request.Name,
                Description = request.Description,
                CreatedByUserId = user.Id,
                OwnerId = user.Id,
                Slug = request.Slug.ToUrlSlug(),
                MetaInfo = request.MetaInfo,
                StorageLimitBytes = Math.Max(0, StorageOptions.DefaultWorkspaceLimitBytes),
                MaxUploadBytes = UploadLimits.Clamp(StorageOptions.DefaultMaxUploadBytes),
            };

            var workspace = await UnitOfWork.Workspaces.AddAsync(entity, cancellationToken);

            await UnitOfWork.CompleteAsync(cancellationToken);
            await TemplateApplicator.ApplyWorkspaceDefaultsAsync(template, workspace.Id, user.Id, cancellationToken);

            var defaultStatus = await UnitOfWork.Statuses.GetTaskStatusByKey(
                                    workspace.Id,
                                    WorkspaceSetupTemplateCatalog.NewStatusKey,
                                    cancellationToken)
                                ?? await UnitOfWork.Statuses.GetFirstTaskStatus(workspace.Id, cancellationToken);

            if (defaultStatus is null)
            {
                return ClientResponse<WorkspaceViewModel>.Failed(AppText.ErrorDefaultTaskStatusNotFound);
            }

            var boardGroups = await TemplateApplicator.ResolveBoardGroupsAsync(
                template,
                workspace.Id,
                cancellationToken);

            var permissions = WorkspaceRolePermissions
                .GetDefaultPermissions(WorkspaceRole.Owner)
                .ToList();

            workspace.WorkspaceUsers.Add(new WorkspaceAppUser
            {
                UserId = user.Id,
                WorkspaceId = workspace.Id,
                Role = WorkspaceRole.Owner,
                Permissions = permissions,
            });

            var projectKey = await UnitOfWork.Projects.GenerateProjectKey(
                workspace.Slug,
                workspace.Id,
                cancellationToken);

            var project = Project.Create(new()
            {
                Name = request.Name,
                Description = request.Description,
                Key = projectKey,
                UserId = user.Id,
                WorkspaceId = workspace.Id,
                DefaultStatusId = defaultStatus.Id,
                BoardGroups = boardGroups,
                MetaInfo = new()
                {
                    Color = request.MetaInfo.Color,
                },
            });

            workspace.Projects.Add(project);

            await UnitOfWork.CompleteAsync(cancellationToken);

            return ClientResponse<WorkspaceViewModel>.Success(workspace.ToViewModel());
        });
    }
}
