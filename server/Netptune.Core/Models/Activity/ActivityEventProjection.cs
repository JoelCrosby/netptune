using System.Text.Json;

using Netptune.Core.Enums;
using Netptune.Core.Events;

namespace Netptune.Core.Models.Activity;

public static class ActivityEventProjection
{
    public static JsonDocument BuildPayload(ActivityEvent activity, ActivityAncestors ancestors)
    {
        var dict = new Dictionary<string, object?>
        {
            ["activityType"] = (int)activity.Type,
            ["field"] = activity.Field?.ToString(),
            ["oldValue"] = activity.OldValue,
            ["newValue"] = activity.NewValue,
            ["oldValueHash"] = activity.OldValueHash,
            ["newValueHash"] = activity.NewValueHash,
            ["recipientUserIds"] = activity.RecipientUserIds,
            ["workspaceSlug"] = ancestors.WorkspaceKey,
            ["projectSlug"] = ancestors.ProjectKey,
            ["boardSlug"] = ancestors.BoardKey,
        };

        if (activity.Meta is not null)
        {
            var existing = JsonDocument.Parse(activity.Meta);
            foreach (var prop in existing.RootElement.EnumerateObject())
            {
                dict[prop.Name] = prop.Value.Clone();
            }
        }

        return JsonDocument.Parse(JsonSerializer.Serialize(dict));
    }

    public static bool TryBuild(CanonicalEventEnvelope envelope, out ActivityEvent activity)
    {
        activity = null!;

        var hasWorkspaceContext = envelope.WorkspaceId.HasValue;
        var hasActor = envelope.ActorUserId is not null || EventKeys.AllowsMissingActor(envelope.EventKey);

        var hasSupportedEntityType = EventEntityTypes.TryParse(envelope.SubjectType, out var entityType);

        var hasNumericEntityId = int.TryParse(envelope.SubjectId, out var entityId);
        var isProjectedEvent = EventKeys.IsProjectedToActivity(envelope.EventKey);
        var canProjectActivity = hasWorkspaceContext &&
            hasActor &&
            hasSupportedEntityType &&
            hasNumericEntityId &&
            isProjectedEvent;

        if (!canProjectActivity)
        {
            return false;
        }

        var payload = envelope.Payload;
        var field = GetPayloadString(payload, "field");
        var activityType = EventKeys.ActivityTypeFor(envelope.EventKey, payload);

        activity = new ActivityEvent
        {
            EventId = envelope.EventId,
            EntityType = entityType,
            UserId = envelope.ActorUserId,
            Agent = envelope.Agent,
            Type = activityType,
            EntityId = entityId,
            WorkspaceId = envelope.WorkspaceId.GetValueOrDefault(),
            Field = Enum.TryParse<TaskChangeField>(field, true, out var parsedField)
                ? parsedField
                : null,
            OldValue = GetPayloadString(payload, "oldValue"),
            NewValue = GetPayloadString(payload, "newValue"),
            RecipientUserIds = GetPayloadStrings(payload, "recipientUserIds"),
            OccurredAt = envelope.OccurredAt,
        };

        return true;
    }

    private static string? GetPayloadString(JsonElement payload, string propertyName)
    {
        var propertyExists = payload.TryGetProperty(propertyName, out var value);
        var propertyHasValue = propertyExists && value.ValueKind is not JsonValueKind.Null;

        return propertyHasValue ? value.ToString() : null;
    }

    private static List<string>? GetPayloadStrings(JsonElement payload, string propertyName)
    {
        var propertyExists = payload.TryGetProperty(propertyName, out var value);

        if (!propertyExists || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return value
            .EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString())
            .Where(item => item is not null)
            .Cast<string>()
            .ToList();
    }
}
