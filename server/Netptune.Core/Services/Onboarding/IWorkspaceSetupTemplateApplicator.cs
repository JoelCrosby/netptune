using Netptune.Core.Onboarding.Templates;

namespace Netptune.Core.Services.Onboarding;

public interface IWorkspaceSetupTemplateApplicator
{
    Task ApplyWorkspaceDefaultsAsync(WorkspaceSetupTemplateDefinition template, int workspaceId, string ownerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CreateBoardGroupOptions>> ResolveBoardGroupsAsync(WorkspaceSetupTemplateDefinition template, int workspaceId, CancellationToken cancellationToken);
}
