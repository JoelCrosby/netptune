using Mediator;

using Netptune.Core.Services;
using Netptune.Core.Services.Ai;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Ai;

namespace Netptune.Handlers.Ai.Queries;

public sealed record GetAiConversationChangeSetsQuery(Guid ConversationId) : IRequest<List<AiChangeSetViewModel>>;

public sealed class GetAiConversationChangeSetsQueryHandler
    : IRequestHandler<GetAiConversationChangeSetsQuery, List<AiChangeSetViewModel>>
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IIdentityService Identity;
    private readonly IAiUndoCatalog UndoCatalog;
    private readonly IAiChangeEditCatalog EditCatalog;
    private readonly IAiChangeRouteIdReader AiChangeRouteIdReader;

    public GetAiConversationChangeSetsQueryHandler(
        INetptuneUnitOfWork unitOfWork,
        IIdentityService identity,
        IAiUndoCatalog undoCatalog,
        IAiChangeEditCatalog editCatalog,
        IAiChangeRouteIdReader aiChangeRouteIdReader)
    {
        UndoCatalog = undoCatalog;
        EditCatalog = editCatalog;
        UnitOfWork = unitOfWork;
        Identity = identity;
        AiChangeRouteIdReader = aiChangeRouteIdReader;
    }

    public async ValueTask<List<AiChangeSetViewModel>> Handle(
        GetAiConversationChangeSetsQuery query,
        CancellationToken cancellationToken)
    {
        var userId = Identity.GetCurrentUserId();
        var workspaceId = await Identity.GetWorkspaceId();
        var changeSets = await UnitOfWork.AiChangeSets.GetForConversation(
            query.ConversationId,
            userId,
            workspaceId,
            cancellationToken);

        if (changeSets.Count == 0)
        {
            return [];
        }

        var changeSetIds = changeSets.Select(changeSet => changeSet.Id).ToList();
        var changes = await UnitOfWork.AiChangeSets.GetChanges(changeSetIds, cancellationToken);
        var changesByChangeSet = changes
            .GroupBy(change => change.ChangeSetId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var routeIds = await AiChangeRouteIdReader.Read(changes, cancellationToken);
        var models = new List<AiChangeSetViewModel>(changeSets.Count);

        foreach (var changeSet in changeSets)
        {
            var hasChanges = changesByChangeSet.TryGetValue(changeSet.Id, out var changeSetChanges);
            var model = AiChangeSetMapper.ToViewModel(
                changeSet,
                hasChanges ? changeSetChanges! : [],
                routeIds,
                UndoCatalog,
                EditCatalog);

            models.Add(model);
        }

        return models;
    }
}
