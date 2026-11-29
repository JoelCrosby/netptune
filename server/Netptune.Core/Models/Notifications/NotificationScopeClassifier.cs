using System.Text.Json;

using Netptune.Core.Enums;
using Netptune.Core.Models.Activity;

namespace Netptune.Core.Models.Notifications;

public static class NotificationScopeClassifier
{
    private sealed record ScopeTransitions(List<NotificationScopeKey> Entered, List<NotificationScopeKey> Exited);

    public static Dictionary<NotificationScopeKey, NotificationSubscriptionEvents> Classify(
        NotificationSubscriptionMatchRequest request,
        IReadOnlyDictionary<int, TaskScopes> scopesByTaskId)
    {
        var hasScopes = scopesByTaskId.TryGetValue(request.EntityId, out var scopes);

        if (!hasScopes)
        {
            return [];
        }

        return Classify(request.ActivityType, scopes!, request.Payload);
    }

    // What one task event means for each scope the task touches. A scope the task entered reads as
    // an addition and one it left as a removal; everything else about the same event is a change
    // inside the scopes the task already sits in.
    public static Dictionary<NotificationScopeKey, NotificationSubscriptionEvents> Classify(
        ActivityType activityType,
        TaskScopes scopes,
        JsonElement? payload)
    {
        var baseline = Baseline(activityType);
        var scopeEvents = new Dictionary<NotificationScopeKey, NotificationSubscriptionEvents>();

        foreach (var key in CurrentKeys(scopes))
        {
            scopeEvents[key] = baseline;
        }

        var transitions = ReadTransitions(activityType, payload);

        foreach (var key in transitions.Exited)
        {
            scopeEvents[key] = NotificationSubscriptionEvents.TaskRemoved;
        }

        foreach (var key in transitions.Entered)
        {
            scopeEvents[key] = NotificationSubscriptionEvents.TaskAdded;
        }

        return scopeEvents;
    }

    private static NotificationSubscriptionEvents Baseline(ActivityType activityType) => activityType switch
    {
        ActivityType.Create => NotificationSubscriptionEvents.TaskCreated,
        ActivityType.Delete => NotificationSubscriptionEvents.TaskRemoved,
        _ => NotificationSubscriptionEvents.TaskUpdated,
    };

    private static IEnumerable<NotificationScopeKey> CurrentKeys(TaskScopes scopes)
    {
        if (scopes.ProjectId.HasValue)
        {
            yield return new NotificationScopeKey(NotificationScope.Project, scopes.ProjectId.Value);
        }

        if (scopes.SprintId.HasValue)
        {
            yield return new NotificationScopeKey(NotificationScope.Sprint, scopes.SprintId.Value);
        }

        foreach (var boardId in scopes.BoardIds)
        {
            yield return new NotificationScopeKey(NotificationScope.Board, boardId);
        }

        foreach (var boardGroupId in scopes.BoardGroupIds)
        {
            yield return new NotificationScopeKey(NotificationScope.BoardGroup, boardGroupId);
        }
    }

    private static ScopeTransitions ReadTransitions(ActivityType activityType, JsonElement? payload)
    {
        var entered = new List<NotificationScopeKey>();
        var exited = new List<NotificationScopeKey>();
        var carriesTransition = payload.HasValue && activityType is ActivityType.Move or ActivityType.Remove;

        if (!carriesTransition)
        {
            return new ScopeTransitions(entered, exited);
        }

        var element = payload!.Value;
        var boardId = ReadNumber(element, "boardId");

        if (activityType is ActivityType.Remove)
        {
            AddKey(exited, NotificationScope.Board, boardId);
            AddKey(exited, NotificationScope.BoardGroup, ReadNumber(element, "groupId"));

            return new ScopeTransitions(entered, exited);
        }

        AddKey(entered, NotificationScope.Board, boardId);
        AddKey(entered, NotificationScope.BoardGroup, ReadNumber(element, "groupId"));
        AddKey(exited, NotificationScope.BoardGroup, ReadNumber(element, "fromGroupId"));

        var movedScope = ScopeForField(ReadText(element, "field"));

        if (movedScope.HasValue)
        {
            AddKey(exited, movedScope.Value, ReadNumberText(element, "oldValue"));
            AddKey(entered, movedScope.Value, ReadNumberText(element, "newValue"));
        }

        return new ScopeTransitions(entered, exited);
    }

    private static void AddKey(List<NotificationScopeKey> keys, NotificationScope scope, int? entityId)
    {
        if (!entityId.HasValue)
        {
            return;
        }

        keys.Add(new NotificationScopeKey(scope, entityId.Value));
    }

    private static NotificationScope? ScopeForField(string? field) => field switch
    {
        nameof(TaskChangeField.Sprint) => NotificationScope.Sprint,
        nameof(TaskChangeField.BoardGroup) => NotificationScope.BoardGroup,
        _ => null,
    };

    private static int? ReadNumber(JsonElement element, string propertyName)
    {
        var exists = element.TryGetProperty(propertyName, out var value);
        var isNumber = exists && value.ValueKind is JsonValueKind.Number;

        if (!isNumber)
        {
            return null;
        }

        return value.TryGetInt32(out var number) ? number : null;
    }

    // Field transitions travel through the ledger as the text form of the value they changed, so a
    // sprint or board group id arrives as a JSON string rather than a number.
    private static int? ReadNumberText(JsonElement element, string propertyName)
    {
        var text = ReadText(element, propertyName);

        if (text is null)
        {
            return null;
        }

        return int.TryParse(text, out var number) ? number : null;
    }

    private static string? ReadText(JsonElement element, string propertyName)
    {
        var exists = element.TryGetProperty(propertyName, out var value);
        var isText = exists && value.ValueKind is JsonValueKind.String;

        return isText ? value.GetString() : null;
    }
}
