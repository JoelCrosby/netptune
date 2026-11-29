using System.Text.Json;

using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Models.Activity;

namespace Netptune.SeedData.Events;

public static class SeedActivityProjection
{
    // A legacy entity.activity-recorded row never reaches the canonical projection: ActivityHandler projects the
    // ActivityEvent it was written from, so reading one back has to undo BuildPayload rather than map the key.
    public static bool TryBuildFromLedger(EventRecord record, out ActivityEvent activity)
    {
        var isLegacyActivity = record.EventKey == EventKeys.EntityActivityRecorded;

        if (isLegacyActivity)
        {
            return TryBuildLegacy(record, out activity);
        }

        var envelope = new CanonicalEventEnvelope
        {
            EventId = record.EventId,
            EventRecordId = record.Id,
            EventKey = record.EventKey,
            SchemaVersion = record.SchemaVersion,
            WorkspaceId = record.WorkspaceId,
            SubjectType = record.SubjectType,
            SubjectId = record.SubjectId,
            SubjectSequence = record.SubjectSequence,
            OccurredAt = record.OccurredAt,
            RecordedAt = record.RecordedAt,
            ActorUserId = record.ActorUserId,
            OriginType = record.OriginType,
            Agent = record.Agent,
            CorrelationId = record.CorrelationId,
            CausationEventId = record.CausationEventId,
            RetentionClass = record.RetentionClass,
            Payload = record.Payload.RootElement,
        };

        return ActivityEventProjection.TryBuild(envelope, out activity);
    }

    private static bool TryBuildLegacy(EventRecord record, out ActivityEvent activity)
    {
        activity = null!;

        var hasWorkspaceContext = record.WorkspaceId.HasValue;
        var hasSupportedEntityType = EventEntityTypes.TryParse(record.SubjectType, out var entityType);
        var hasNumericEntityId = int.TryParse(record.SubjectId, out var entityId);
        var payload = record.Payload.RootElement;
        var hasActivityType = payload.TryGetProperty("activityType", out var activityType);
        var canProjectActivity = hasWorkspaceContext && hasSupportedEntityType && hasNumericEntityId && hasActivityType;

        if (!canProjectActivity)
        {
            return false;
        }

        var field = GetPayloadString(payload, "field");
        var hasField = Enum.TryParse<TaskChangeField>(field, true, out var parsedField);

        activity = new ActivityEvent
        {
            EventId = record.EventId,
            EntityType = entityType,
            UserId = record.ActorUserId,
            Agent = record.Agent,
            Type = (ActivityType)activityType.GetInt32(),
            EntityId = entityId,
            WorkspaceId = record.WorkspaceId.GetValueOrDefault(),
            Field = hasField ? parsedField : null,
            OldValue = GetPayloadString(payload, "oldValue"),
            NewValue = GetPayloadString(payload, "newValue"),
            OldValueHash = GetPayloadString(payload, "oldValueHash"),
            NewValueHash = GetPayloadString(payload, "newValueHash"),
            RecipientUserIds = GetPayloadStrings(payload, "recipientUserIds"),
            OccurredAt = record.OccurredAt,
            IpAddress = record.IpAddress?.ToString(),
            UserAgent = record.UserAgent,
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
        var isArray = propertyExists && value.ValueKind == JsonValueKind.Array;

        if (!isArray)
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
