using Netptune.Core.Enums;
using Netptune.Core.Repositories;

namespace Netptune.Core.Models.Activity;

public static class ActivityAncestorResolver
{
    public static async Task<ActivityAncestors> Resolve(
        IAncestorRepository ancestors,
        EntityType entityType,
        int entityId,
        CancellationToken cancellationToken)
    {
        return entityType switch
        {
            EntityType.Task => await ancestors.GetProjectTaskAncestors(entityId, cancellationToken),
            EntityType.BoardGroup => await ancestors.GetBoardGroupAncestors(entityId, cancellationToken),
            EntityType.Board => await ancestors.GetBoardAncestors(entityId, cancellationToken),
            EntityType.Project => await ancestors.GetProjectAncestors(entityId, cancellationToken),
            EntityType.Sprint => await ancestors.GetSprintAncestors(entityId, cancellationToken),
            _ => new ActivityAncestors(),
        };
    }
}
