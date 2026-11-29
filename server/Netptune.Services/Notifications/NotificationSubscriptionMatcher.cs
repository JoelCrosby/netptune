using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Notifications;
using Netptune.Core.Repositories;
using Netptune.Core.Services.Notifications;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Notifications;

public sealed class NotificationSubscriptionMatcher : INotificationSubscriptionMatcher
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public NotificationSubscriptionMatcher(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    public async Task<NotificationSubscriptionFanOut> Build(
        IReadOnlyCollection<NotificationSubscriptionMatchRequest> requests,
        CancellationToken cancellationToken)
    {
        var taskRequests = requests.Where(request => request.EntityType is EntityType.Task).ToList();

        if (taskRequests.Count == 0)
        {
            return NotificationSubscriptionFanOut.Empty;
        }

        var taskIds = taskRequests.Select(request => request.EntityId).Distinct().ToList();
        var scopesByTaskId = await UnitOfWork.Ancestors.GetTaskScopes(taskIds, cancellationToken);
        var subscriptions = new List<NotificationSubscription>();

        foreach (var workspace in taskRequests.GroupBy(request => request.WorkspaceId))
        {
            var keys = workspace
                .SelectMany(request => NotificationScopeClassifier.Classify(request, scopesByTaskId).Keys)
                .Distinct()
                .ToList();

            if (keys.Count == 0)
            {
                continue;
            }

            var query = BuildQuery(workspace.Key, keys);
            var matches = await UnitOfWork.NotificationSubscriptions.GetForScopes(query, cancellationToken);

            subscriptions.AddRange(matches);
        }

        return new NotificationSubscriptionFanOut(scopesByTaskId, subscriptions);
    }

    private static NotificationSubscriptionScopeQuery BuildQuery(
        int workspaceId,
        IEnumerable<NotificationScopeKey> keys)
    {
        var byScope = keys.ToLookup(key => key.Scope, key => key.EntityId);

        return new NotificationSubscriptionScopeQuery
        {
            WorkspaceId = workspaceId,
            ProjectIds = byScope[NotificationScope.Project].ToList(),
            BoardIds = byScope[NotificationScope.Board].ToList(),
            BoardGroupIds = byScope[NotificationScope.BoardGroup].ToList(),
            SprintIds = byScope[NotificationScope.Sprint].ToList(),
        };
    }
}
