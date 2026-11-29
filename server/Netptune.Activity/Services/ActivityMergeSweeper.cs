using System.Text.Json;

using Microsoft.Extensions.Logging;

using Netptune.Core.Entities;
using Netptune.Core.Models.Activity;
using Netptune.Core.Models.Notifications;
using Netptune.Core.Services.Notifications;
using Netptune.Core.UnitOfWork;

namespace Netptune.Activity.Services;

internal sealed class ActivityMergeSweeper
{
    private const int BatchSize = 200;

    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly INotificationEventPublisher NotificationEvents;
    private readonly INotificationRecipientResolver RecipientResolver;
    private readonly INotificationSubscriptionMatcher SubscriptionMatcher;
    private readonly ILogger<ActivityMergeSweeper> Logger;

    public ActivityMergeSweeper(
        INetptuneUnitOfWork unitOfWork,
        INotificationEventPublisher notificationEvents,
        INotificationRecipientResolver recipientResolver,
        INotificationSubscriptionMatcher subscriptionMatcher,
        ILogger<ActivityMergeSweeper> logger)
    {
        UnitOfWork = unitOfWork;
        NotificationEvents = notificationEvents;
        RecipientResolver = recipientResolver;
        SubscriptionMatcher = subscriptionMatcher;
        Logger = logger;
    }

    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var notified = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var claimed = await UnitOfWork.ActivityEntries.ClaimExpiredEntries(BatchSize, cancellationToken);

            if (claimed.Count == 0)
            {
                break;
            }

            notified += await FinaliseAsync(claimed, cancellationToken);

            if (claimed.Count < BatchSize)
            {
                break;
            }
        }

        return notified;
    }

    private async Task<int> FinaliseAsync(List<ActivityEntry> claimed, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var live = new List<ActivityEntry>();

        foreach (var entry in claimed)
        {

            if (!ActivityEntryMeta.IsNoOpBurst(entry.Meta))
            {
                live.Add(entry);

                continue;
            }

            entry.IsDeleted = true;
            entry.IsOpen = false;
            entry.UpdatedAt = now;

            Logger.LogDebug(
                "ActivityMergeWindowJob: discarded no-op burst {EntryId} ({RevisionCount} revisions)",
                entry.Id,
                entry.RevisionCount);
        }

        var notifications = await BuildNotificationsAsync(live, cancellationToken);

        if (notifications.Count > 0)
        {
            await UnitOfWork.Notifications.AddRangeAsync(notifications, cancellationToken);
        }

        await UnitOfWork.CompleteAsync(cancellationToken);

        if (notifications.Count == 0)
        {
            return 0;
        }

        await NotificationEvents.PublishManyAsync(
            notifications.Select(notification => new UserNotificationEvent(
                notification.UserId,
                new NotificationEvent(notification.Id, false))),
            cancellationToken);

        return notifications.Count;
    }

    private async Task<List<Notification>> BuildNotificationsAsync(
        List<ActivityEntry> entries,
        CancellationToken cancellationToken)
    {
        var notifications = new List<Notification>();

        if (entries.Count == 0)
        {
            return notifications;
        }

        var workspaceIds = entries.Select(entry => entry.WorkspaceId).Distinct().ToList();

        var usersByWorkspace = await UnitOfWork.WorkspaceUsers.GetWorkspaceUserIdsByWorkspaceIds(workspaceIds, cancellationToken);

        var matchRequests = entries.Select(ToMatchRequest).ToList();
        var fanOut = await SubscriptionMatcher.Build(matchRequests, cancellationToken);

        foreach (var entry in entries)
        {

            if (!usersByWorkspace.TryGetValue(entry.WorkspaceId, out var allUserIds))
            {
                continue;
            }

            if (entry.LastEventRecordId == 0)
            {
                Logger.LogWarning("ActivityMergeWindowJob: entry {EntryId} has no source ledger row, skipping", entry.Id);

                continue;
            }

            var addressedUserIds = ReadRecipientUserIds(entry.Meta);
            var subscribedUserIds = fanOut.Recipients(ToMatchRequest(entry));
            var requestedUserIds = addressedUserIds.Concat(subscribedUserIds).Distinct().ToList();
            var recipients = await RecipientResolver.Resolve(
                new NotificationRecipientRequest
                {
                    RequestedUserIds = requestedUserIds,
                    WorkspaceUserIds = allUserIds,
                    ActorUserId = entry.UserId,
                    WorkspaceId = entry.WorkspaceId,
                    ActivityType = entry.ActivityType,
                },
                cancellationToken);

            if (recipients.Count == 0)
            {
                continue;
            }

            notifications.AddRange(recipients.Select(userId => new Notification
            {
                UserId = userId,
                EventRecordId = entry.LastEventRecordId,
                ActivityEntryId = entry.Id,
                IsRead = false,
                WorkspaceId = entry.WorkspaceId,
                EntityType = entry.EntityType,
                ActivityType = entry.ActivityType,
                CreatedByUserId = entry.UserId,
                OwnerId = entry.UserId,
            }));
        }

        return notifications;
    }

    // No payload: a merged entry stands for a burst of field edits, which is a change within the
    // scopes the task already sits in rather than a move between them.
    private static NotificationSubscriptionMatchRequest ToMatchRequest(ActivityEntry entry)
    {
        return new NotificationSubscriptionMatchRequest
        {
            WorkspaceId = entry.WorkspaceId,
            EntityType = entry.EntityType,
            EntityId = entry.EntityId,
            ActivityType = entry.ActivityType,
        };
    }

    private static List<string> ReadRecipientUserIds(JsonDocument? meta)
    {
        if (meta is null)
        {
            return [];
        }

        var hasRecipients = meta.RootElement.TryGetProperty("recipientUserIds", out var recipients);
        var recipientsAreArray = hasRecipients && recipients.ValueKind == JsonValueKind.Array;

        if (!recipientsAreArray)
        {
            return [];
        }

        return recipients
            .EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString())
            .Where(item => item is not null)
            .Cast<string>()
            .ToList();
    }
}
