using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Activity;

namespace Netptune.Core.Models.Notifications;

// Resolves which people a batch of task events reaches through their per-scope subscriptions. Built
// once per batch rather than per event: a bulk move logs one event per task, and a lookup per event
// would put two more queries inside the notification transaction for every card moved.
public sealed class NotificationSubscriptionFanOut
{
    private static readonly IReadOnlyList<string> NoRecipients = [];

    public static readonly NotificationSubscriptionFanOut Empty = new(new Dictionary<int, TaskScopes>(), []);

    private readonly IReadOnlyDictionary<int, TaskScopes> ScopesByTaskId;
    private readonly ILookup<int, NotificationSubscription> SubscriptionsByWorkspace;

    public NotificationSubscriptionFanOut(
        IReadOnlyDictionary<int, TaskScopes> scopesByTaskId,
        IEnumerable<NotificationSubscription> subscriptions)
    {
        ScopesByTaskId = scopesByTaskId;
        SubscriptionsByWorkspace = subscriptions.ToLookup(subscription => subscription.WorkspaceId);
    }

    public IReadOnlyList<string> Recipients(NotificationSubscriptionMatchRequest request)
    {
        if (request.EntityType is not EntityType.Task)
        {
            return NoRecipients;
        }

        var scopeEvents = NotificationScopeClassifier.Classify(request, ScopesByTaskId);

        if (scopeEvents.Count == 0)
        {
            return NoRecipients;
        }

        return SubscriptionsByWorkspace[request.WorkspaceId]
            .Where(subscription => Matches(subscription, scopeEvents))
            .Select(subscription => subscription.UserId)
            .Distinct()
            .ToList();
    }

    private static bool Matches(
        NotificationSubscription subscription,
        IReadOnlyDictionary<NotificationScopeKey, NotificationSubscriptionEvents> scopeEvents)
    {
        var key = new NotificationScopeKey(subscription.Scope, subscription.ScopeEntityId);
        var coversScope = scopeEvents.TryGetValue(key, out var events);
        var coversEvent = coversScope && (subscription.Events & events) != NotificationSubscriptionEvents.None;

        return coversEvent;
    }
}
