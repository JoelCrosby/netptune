using Netptune.Core.Enums;
using Netptune.Core.Models.Files;

namespace Netptune.Core.Services.Storage;

public interface IBrandingSlots
{
    Task<BrandingSlot?> Resolve(BrandingImageTarget target, int? targetId, int workspaceId, CancellationToken cancellationToken);
}
