using Netptune.Core.Entities;
using Netptune.Core.Requests;
using Netptune.Core.Responses.Common;
using Netptune.Core.ViewModels.Workspace;

namespace Netptune.Core.Services.Workspaces;

public interface IWorkspaceFactory
{
    Task<ClientResponse<WorkspaceViewModel>> CreateAsync(AddWorkspaceRequest request, AppUser user, CancellationToken cancellationToken = default);
}
