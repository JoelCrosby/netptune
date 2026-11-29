using Netptune.Core.Entities;
using Netptune.Core.Localization;
using Netptune.Core.Relations;
using Netptune.Core.Services.Relations;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Relations;

public sealed class TaskRelationRules : ITaskRelationRules
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public TaskRelationRules(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    public async Task<string?> FindViolation(
        RelationType relationType,
        int sourceTaskId,
        int targetTaskId,
        CancellationToken cancellationToken)
    {
        var isLinked = await UnitOfWork.ProjectTaskRelations.Exists(relationType.Id, sourceTaskId, targetTaskId, cancellationToken);

        if (isLinked)
        {
            return AppText.ErrorTasksAlreadyLinkedRelation;
        }

        var hasSingleSource = RelationTypeRules.HasSingleSource(relationType.Category);

        if (hasSingleSource)
        {
            var hasSource = await UnitOfWork.ProjectTaskRelations.HasExistingSource(relationType.Id, targetTaskId, cancellationToken);

            if (hasSource)
            {
                return Localized.Format(AppText.ErrorTaskAlreadyLinkTaskCanOnlyOne, relationType.Name);
            }
        }

        var isAcyclic = RelationTypeRules.IsAcyclic(relationType.Category);

        if (isAcyclic)
        {
            var wouldCycle = await UnitOfWork.ProjectTaskRelations.WouldCreateCycle(relationType.Id, sourceTaskId, targetTaskId, cancellationToken);

            if (wouldCycle)
            {
                return Localized.Format(AppText.ErrorWouldCreateCircularChain, relationType.Name);
            }
        }

        return null;
    }
}
