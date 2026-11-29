using System.Net;
using System.Text.Json;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using Netptune.Activity.Realtime;
using Netptune.Activity.Services;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Models.Activity;
using Netptune.Core.Models.Notifications;
using Netptune.Core.Services.Notifications;
using Netptune.Core.Services.Realtime;
using Netptune.Core.UnitOfWork;
using Netptune.Data.Contexts;

namespace Netptune.Activity.Handlers;

public sealed class ActivityHandler :
    IRequestHandler<ActivityMessage>,
    IRequestHandler<CanonicalEventEnvelope>
{
    private const string CanonicalConsumerKey = "activity-projection-v1";
    private const int MaxUpsertAttempts = 3;

    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly INotificationEventPublisher NotificationEvents;
    private readonly IWorkspaceRefreshQueue RefreshQueue;
    private readonly INotificationRecipientResolver RecipientResolver;
    private readonly INotificationSubscriptionMatcher SubscriptionMatcher;
    private readonly ActivityMergeOptions Merge;
    private readonly DataContext? Context;

    public ActivityHandler(
        INetptuneUnitOfWork unitOfWork,
        INotificationEventPublisher notificationEvents,
        IWorkspaceRefreshQueue refreshQueue,
        INotificationRecipientResolver recipientResolver,
        INotificationSubscriptionMatcher subscriptionMatcher,
        IOptions<ActivityMergeOptions> merge,
        DataContext? context = null)
    {
        UnitOfWork = unitOfWork;
        NotificationEvents = notificationEvents;
        RefreshQueue = refreshQueue;
        RecipientResolver = recipientResolver;
        SubscriptionMatcher = subscriptionMatcher;
        Merge = merge.Value;
        Context = context;
    }

    private sealed record ActivityRecord(ActivityEvent Event, EventRecord Log, ActivityAncestors Ancestors)
    {
        public int WorkspaceId => Event.WorkspaceId;

        public EntityType EntityType => Event.EntityType;

        public int EntityId => Event.EntityId!.Value;

        public string? UserId => Event.UserId;

        public string Agent => Event.Agent ?? string.Empty;
    }

    private sealed record ActivityReferenceInput(string Role, EntityType EntityType, int? EntityId);

    public async ValueTask<Unit> Handle(ActivityMessage request, CancellationToken cancellationToken)
    {
        var events = await FilterProcessedEvents(request.Events, cancellationToken);

        if (events.Count == 0)
        {
            return default;
        }

        var records = new List<ActivityRecord>();

        foreach (var activity in events)
        {
            if (activity.EntityId is null)
            {
                throw new Exception("IActivityEvent EntityId cannot be null.");
            }

            var ancestors = await ActivityAncestorResolver.Resolve(
                UnitOfWork,
                activity.EntityType,
                activity.EntityId.Value,
                cancellationToken);

            var log = new EventRecord
            {
                EventId = activity.EventId,
                WorkspaceId = activity.WorkspaceId,
                EventKey = EventKeys.EntityActivityRecorded,
                SchemaVersion = 1,
                SubjectType = EventEntityTypes.From(activity.EntityType),
                SubjectId = activity.EntityId.Value.ToString(),
                OccurredAt = activity.OccurredAt,
                RecordedAt = DateTime.UtcNow,
                ActorUserId = activity.UserId,
                OriginType = activity.Agent is null ? EventOriginType.User : EventOriginType.Assistant,
                Agent = activity.Agent,
                IpAddress = IPAddress.TryParse(activity.IpAddress, out var ipAddress) ? ipAddress : null,
                UserAgent = activity.UserAgent,
                RetentionClass = EventRetentionClasses.Audit,
                Payload = BuildPayload(activity, ancestors),
                References = BuildReferences(ancestors),
            };

            await UnitOfWork.EventRecords.AddAsync(log, cancellationToken);

            records.Add(new(activity, log, ancestors));
        }

        var notifications = new List<Notification>();

        // One transaction, because a committed ledger row is what FilterProcessedEvents treats as "already
        // processed". If the ledger could commit without the entries and notifications it stands for, a pod
        // killed mid-message (KEDA scales these down routinely) would leave the events marked processed with
        // nothing to show for them, and the redelivery would filter them out for good.
        await UnitOfWork.Transaction(async () =>
        {
            await UnitOfWork.CompleteAsync(cancellationToken);

            await ProjectEntriesAsync(records, cancellationToken);

            notifications = await CreateNotificationsAsync(records.Where(IsDiscrete).ToList(), cancellationToken);
        });

        // After the commit only — the push carries the notification's id, and a client that fetches it before
        // the transaction lands is told about a notification that does not exist yet.
        await PublishNotificationEventsAsync(notifications, cancellationToken);

        QueueActivityRefresh(records);

        return default;
    }

    public async ValueTask<Unit> Handle(
        CanonicalEventEnvelope request,
        CancellationToken cancellationToken)
    {
        var hasProjectionContext = Context is not null;
        var hasProjectableActivity = TryBuildActivityEvent(request, out var activity);
        var canHandleEvent = hasProjectionContext && hasProjectableActivity;

        if (!canHandleEvent)
        {
            return default;
        }

        var context = Context!;
        var alreadyProjected = await context.EventConsumerReceipts.AnyAsync(
            receipt => receipt.ConsumerKey == CanonicalConsumerKey && receipt.EventId == request.EventId,
            cancellationToken);

        if (alreadyProjected)
        {
            return default;
        }

        var log = await context.EventRecords
            .SingleOrDefaultAsync(record => record.Id == request.EventRecordId, cancellationToken);

        if (log is null)
        {
            throw new InvalidOperationException(
                $"Canonical event record {request.EventRecordId} could not be loaded for projection.");
        }

        var ancestors = await ActivityAncestorResolver.Resolve(
            UnitOfWork,
            activity.EntityType,
            activity.EntityId!.Value,
            cancellationToken);
        var record = new ActivityRecord(activity, log, ancestors);
        var notifications = new List<Notification>();

        await UnitOfWork.Transaction(async () =>
        {
            await ProjectEntriesAsync([record], cancellationToken);
            List<ActivityRecord> notificationRecords = IsDiscrete(record) ? [record] : [];

            notifications = await CreateNotificationsAsync(notificationRecords, cancellationToken);

            context.EventConsumerReceipts.Add(new EventConsumerReceipt
            {
                ConsumerKey = CanonicalConsumerKey,
                EventId = request.EventId,
                ProcessedAt = DateTime.UtcNow,
            });

            await UnitOfWork.CompleteAsync(cancellationToken);
        });

        await PublishNotificationEventsAsync(notifications, cancellationToken);

        QueueActivityRefresh([record]);

        return default;
    }

    // User and assistant changes are broadcast by the request that made them, so only background work needs a
    // push once its entries exist. A push for every edit would also refresh everything in clients too old to
    // know this scope.
    private void QueueActivityRefresh(IEnumerable<ActivityRecord> records)
    {
        var workspaceIds = records
            .Where(record => record.Log.OriginType is EventOriginType.Automation or EventOriginType.System)
            .Select(record => record.WorkspaceId)
            .Distinct();

        foreach (var workspaceId in workspaceIds)
        {
            RefreshQueue.Enqueue(workspaceId, [WorkspaceEventScopes.Activity]);
        }
    }

    private static bool TryBuildActivityEvent(
        CanonicalEventEnvelope envelope,
        out ActivityEvent activity)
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

    private bool IsDiscrete(ActivityRecord record) => !Merge.IsMergeable(record.Event.Type);

    private async Task<List<ActivityEvent>> FilterProcessedEvents(List<ActivityEvent> events, CancellationToken cancellationToken)
    {
        var eventIds = events.Select(activity => activity.EventId).ToList();

        if (eventIds.Count == 0)
        {
            return events;
        }

        var processed = await UnitOfWork.EventRecords.GetExistingEventIds(eventIds, cancellationToken);
        var seen = new HashSet<Guid>();

        return events
            .Where(activity => !processed.Contains(activity.EventId) && seen.Add(activity.EventId))
            .ToList();
    }

    #region Entries

    private async Task ProjectEntriesAsync(List<ActivityRecord> records, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var groups = records.GroupBy(record =>
            (record.WorkspaceId, record.EntityType, record.EntityId, record.UserId, record.Agent));

        foreach (var group in groups)
        {
            var (workspaceId, entityType, entityId, userId, _) = group.Key;

            if (userId is not null)
            {
                await UnitOfWork.ActivityEntries.ExpireEntriesForOtherUsers(
                    workspaceId,
                    entityType,
                    entityId,
                    userId,
                    now,
                    cancellationToken);
            }

            var mergeable = group.Where(record => !IsDiscrete(record)).ToList();

            foreach (var record in group.Where(IsDiscrete))
            {
                await UnitOfWork.ActivityEntries.AddAsync(BuildDiscreteEntry(record, now), cancellationToken);
            }

            if (mergeable.Count == 0)
            {
                continue;
            }

            await UpsertEntryAsync(mergeable, now, cancellationToken);
        }

        await UnitOfWork.CompleteAsync(cancellationToken);
    }

    private async Task UpsertEntryAsync(List<ActivityRecord> mergeable, DateTime now, CancellationToken cancellationToken)
    {
        var upsert = BuildUpsert(mergeable);

        for (var attempt = 0; attempt < MaxUpsertAttempts; attempt++)
        {
            var result = await UnitOfWork.ActivityEntries.UpsertEntry(
                upsert,
                now,
                Merge.WindowDuration,
                Merge.MaxWindowDuration,
                cancellationToken);

            if (result is UpsertEntryResult.Upserted)
            {
                return;
            }

            await UnitOfWork.ActivityEntries.CloseStaleEntry(
                upsert.WorkspaceId,
                upsert.EntityType,
                upsert.EntityId,
                upsert.UserId,
                upsert.Agent,
                now,
                cancellationToken);
        }

        throw new InvalidOperationException(
            $"Could not upsert an activity entry for entity {upsert.EntityType}:{upsert.EntityId} after {MaxUpsertAttempts} attempts.");
    }

    private static ActivityEntryUpsert BuildUpsert(List<ActivityRecord> mergeable)
    {
        var events = mergeable.Select(record => record.Event).ToList();
        var last = mergeable[^1];

        var types = mergeable.Select(record => record.Event.Type).Distinct().ToList();

        return new()
        {
            WorkspaceId = last.WorkspaceId,
            EntityType = last.EntityType,
            EntityId = last.EntityId,
            UserId = last.UserId!,
            Agent = last.Agent,

            ActivityType = types.Count == 1 ? types[0] : ActivityType.Modify,

            ChangedFields = ActivityEntryMeta.ChangedFields(events),
            MetaJson = ActivityEntryMeta.Build(events),
            LastEventRecordId = last.Log.Id,

            FirstOccurredAt = mergeable.Min(record => record.Log.OccurredAt),
            LastOccurredAt = mergeable.Max(record => record.Log.OccurredAt),
            RevisionCount = mergeable.Count,

            WorkspaceSlug = last.Ancestors.WorkspaceKey,
            ProjectId = last.Ancestors.ProjectId,
            ProjectSlug = last.Ancestors.ProjectKey,
            BoardId = last.Ancestors.BoardId,
            BoardSlug = last.Ancestors.BoardKey,
            BoardGroupId = last.Ancestors.BoardGroupId,
            TaskId = last.Ancestors.TaskId,
        };
    }

    private static ActivityEntry BuildDiscreteEntry(ActivityRecord record, DateTime now)
    {
        var events = new List<ActivityEvent> { record.Event };

        return new()
        {
            WorkspaceId = record.WorkspaceId,
            WorkspaceSlug = record.Ancestors.WorkspaceKey,
            EntityType = record.EntityType,
            EntityId = record.EntityId,
            UserId = record.UserId,
            Agent = record.Agent,
            ActivityType = record.Event.Type,
            ChangedFields = ActivityEntryMeta.ChangedFields(events),
            Meta = JsonDocument.Parse(record.Log.Payload.RootElement.GetRawText()),
            LastEventRecordId = record.Log.Id,
            FirstOccurredAt = record.Log.OccurredAt,
            LastOccurredAt = record.Log.OccurredAt,
            RevisionCount = 1,
            IsOpen = false,
            WindowExpiresAt = record.Log.OccurredAt,
            NotifiedAt = now,
            ProjectId = record.Ancestors.ProjectId,
            ProjectSlug = record.Ancestors.ProjectKey,
            BoardId = record.Ancestors.BoardId,
            BoardSlug = record.Ancestors.BoardKey,
            BoardGroupId = record.Ancestors.BoardGroupId,
            TaskId = record.Ancestors.TaskId,
            CreatedByUserId = record.UserId,
            OwnerId = record.UserId,
        };
    }

    #endregion

    #region Notifications

    private async Task<List<Notification>> CreateNotificationsAsync(List<ActivityRecord> records, CancellationToken cancellationToken)
    {

        if (records.Count == 0)
        {
            return [];
        }

        var workspaceIds = records.Select(record => record.WorkspaceId).Distinct().ToList();

        var usersByWorkspace = await UnitOfWork.WorkspaceUsers.GetWorkspaceUserIdsByWorkspaceIds(workspaceIds, cancellationToken);

        var notifiable = records.Where(record => ActivityNotificationPolicy.IsNotifiable(record.Event.Type)).ToList();
        var matchRequests = notifiable.Select(ToMatchRequest).ToList();
        var fanOut = await SubscriptionMatcher.Build(matchRequests, cancellationToken);

        var allNotifications = new List<Notification>();

        foreach (var record in notifiable)
        {
            var (activity, log, _) = record;

            if (!usersByWorkspace.TryGetValue(activity.WorkspaceId, out var allUserIds))
            {
                continue;
            }

            var subscribedUserIds = fanOut.Recipients(ToMatchRequest(record));
            var addressedUserIds = activity.RecipientUserIds ?? [];
            var candidateUserIds = addressedUserIds.Concat(subscribedUserIds).Distinct().ToList();

            var recipients = await RecipientResolver.Resolve(
                new NotificationRecipientRequest
                {
                    RequestedUserIds = candidateUserIds,
                    WorkspaceUserIds = allUserIds,
                    ActorUserId = activity.UserId,
                    WorkspaceId = activity.WorkspaceId,
                    ActivityType = activity.Type,
                },
                cancellationToken);

            if (recipients.Count == 0)
            {
                continue;
            }

            var activityNotifications = recipients.Select(userId => new Notification
            {
                UserId = userId,
                EventRecordId = log.Id,
                IsRead = false,
                WorkspaceId = activity.WorkspaceId,
                EntityType = activity.EntityType,
                ActivityType = activity.Type,
                CreatedByUserId = activity.UserId,
                OwnerId = activity.UserId,
            });

            allNotifications.AddRange(activityNotifications);
        }

        if (allNotifications.Count == 0)
        {
            return allNotifications;
        }

        await UnitOfWork.Notifications.AddRangeAsync(allNotifications, cancellationToken);
        await UnitOfWork.CompleteAsync(cancellationToken);

        return allNotifications;
    }

    private static NotificationSubscriptionMatchRequest ToMatchRequest(ActivityRecord record)
    {
        return new NotificationSubscriptionMatchRequest
        {
            WorkspaceId = record.WorkspaceId,
            EntityType = record.EntityType,
            EntityId = record.EntityId,
            ActivityType = record.Event.Type,
            Payload = record.Log.Payload.RootElement,
        };
    }

    private static JsonDocument BuildPayload(ActivityEvent activity, ActivityAncestors ancestors)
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

    private static HashSet<EventReference> BuildReferences(ActivityAncestors ancestors)
    {
        var references = new HashSet<EventReference>();

        AddReference(
            references,
            new ActivityReferenceInput(EventReferenceRoles.Scope, EntityType.Project, ancestors.ProjectId));
        AddReference(
            references,
            new ActivityReferenceInput(EventReferenceRoles.Scope, EntityType.Board, ancestors.BoardId));
        AddReference(
            references,
            new ActivityReferenceInput(EventReferenceRoles.Scope, EntityType.BoardGroup, ancestors.BoardGroupId));
        AddReference(
            references,
            new ActivityReferenceInput(EventReferenceRoles.Parent, EntityType.Task, ancestors.TaskId));

        return references;
    }

    private static void AddReference(
        ISet<EventReference> references,
        ActivityReferenceInput input)
    {

        if (!input.EntityId.HasValue)
        {
            return;
        }

        references.Add(new EventReference
        {
            Role = input.Role,
            EntityType = EventEntityTypes.From(input.EntityType),
            EntityId = input.EntityId.Value.ToString(),
        });
    }

    private Task PublishNotificationEventsAsync(
        List<Notification> notifications,
        CancellationToken cancellationToken)
    {

        if (notifications.Count == 0)
        {
            return Task.CompletedTask;
        }

        var events = notifications.Select(notification =>
            new UserNotificationEvent(
                notification.UserId,
                new NotificationEvent(notification.Id, false)));

        return NotificationEvents.PublishManyAsync(events, cancellationToken);
    }

    #endregion
}
