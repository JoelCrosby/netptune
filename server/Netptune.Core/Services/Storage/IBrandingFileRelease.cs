using Netptune.Core.Entities;

namespace Netptune.Core.Services.Storage;

public interface IBrandingFileRelease
{
    Task Release(WorkspaceFile file, string userId, CancellationToken cancellationToken);
}
