using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Activity;
using Netptune.Core.Models.Notifications;
using Netptune.Core.Preferences;
using Netptune.Data.Contexts;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

// Notifies who the activity server would have: a discrete event reaches the users it addresses and the members
// whose subscriptions covered it at the time, as ActivityHandler does, and a merged burst of edits does the same
// once its window closes, as ActivityMergeSweeper does. Automation notifications are not projected here, because
// NotifyTaskAssigneesHandler writes those itself and AutomationEffectSeeder seeds them.
public sealed class NotificationSeeder : ISeeder
{
    private static readonly ActivityMergeOptions Merge = new();

    private sealed record Candidate
    {
        public required EventRecord Record { get; init; }

        public required ActivityType ActivityType { get; init; }

        public required int EntityId { get; init; }

        public required EntityType EntityType { get; init; }

        public required DateTime OccurredAt { get; init; }

        public required string? ActorUserId { get; init; }

        public IReadOnlyCollection<string> AddressedUserIds { get; init; } = [];

        public ActivityEntry? Entry { get; init; }

        public NotificationSubscriptionMatchRequest MatchRequest { get; init; } = null!;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var readBefore = context.Now.AddDays(-21);
        var scopesByTaskId = TaskScopesOf(context);
        var discreteCandidates = context.EventRecords.Select(DiscreteCandidate).OfType<Candidate>();
        var mergedCandidates = context.ActivityEntries
            .Select(entry => MergedCandidate(context, entry))
            .OfType<Candidate>();
        var candidates = discreteCandidates
            .Concat(mergedCandidates)
            .OrderBy(candidate => candidate.OccurredAt)
            .ToList();
        var deliveries = candidates
            .SelectMany(candidate => RecipientsOf(context, candidate, scopesByTaskId), (candidate, userId) => (candidate, userId))
            .ToList();
        var notifications = deliveries.Select((delivery, index) =>
        {
            var (candidate, userId) = delivery;
            var isOld = candidate.OccurredAt < readBefore;

            return new Notification
            {
                EventRecord = candidate.Record,
                ActivityEntryId = candidate.Entry?.Id,
                UserId = userId,
                WorkspaceId = candidate.Record.WorkspaceId!.Value,
                IsRead = isOld || index % 3 == 0,
                EntityType = candidate.EntityType,
                ActivityType = candidate.ActivityType,
                CreatedAt = candidate.OccurredAt,
                CreatedByUserId = candidate.ActorUserId,
                OwnerId = candidate.ActorUserId,
            };
        }).ToList();

        context.Notifications.AddRange(notifications);

        await dbContext.Notifications.AddRangeAsync(context.Notifications, ct);
    }

    private static Candidate? DiscreteCandidate(EventRecord record)
    {
        var isProjectable = SeedActivityProjection.TryBuildFromLedger(record, out var activity);

        if (!isProjectable)
        {
            return null;
        }

        var isMerged = Merge.IsMergeable(activity.Type);
        var isNotifiable = ActivityNotificationPolicy.IsNotifiable(activity.Type);
        var isWrittenByItsAction = activity.Type == ActivityType.AutomationNotification;
        var notifiesHere = !isMerged && isNotifiable && !isWrittenByItsAction;

        if (!notifiesHere)
        {
            return null;
        }

        return new Candidate
        {
            Record = record,
            ActivityType = activity.Type,
            EntityId = activity.EntityId!.Value,
            EntityType = activity.EntityType,
            OccurredAt = record.OccurredAt,
            ActorUserId = activity.UserId,
            AddressedUserIds = activity.RecipientUserIds ?? [],
            MatchRequest = new NotificationSubscriptionMatchRequest
            {
                WorkspaceId = activity.WorkspaceId,
                EntityType = activity.EntityType,
                EntityId = activity.EntityId.Value,
                ActivityType = activity.Type,
                Payload = record.Payload.RootElement,
            },
        };
    }

    private static Candidate? MergedCandidate(SeedContext context, ActivityEntry entry)
    {
        var isMerged = Merge.IsMergeable(entry.ActivityType);
        var isNoOpBurst = ActivityEntryMeta.IsNoOpBurst(entry.Meta);

        if (!isMerged || isNoOpBurst)
        {
            return null;
        }

        var lastRecord = context.EventRecords.Single(record => record.Id == entry.LastEventRecordId);

        return new Candidate
        {
            Record = lastRecord,
            Entry = entry,
            ActivityType = entry.ActivityType,
            EntityId = entry.EntityId,
            EntityType = entry.EntityType,
            OccurredAt = entry.WindowExpiresAt,
            ActorUserId = entry.UserId,
            MatchRequest = new NotificationSubscriptionMatchRequest
            {
                WorkspaceId = entry.WorkspaceId,
                EntityType = entry.EntityType,
                EntityId = entry.EntityId,
                ActivityType = entry.ActivityType,
            },
        };
    }

    private static List<string> RecipientsOf(
        SeedContext context,
        Candidate candidate,
        Dictionary<int, TaskScopes> scopesByTaskId)
    {
        var workspaceId = candidate.MatchRequest.WorkspaceId;
        var subscriptionsThen = context.NotificationSubscriptions
            .Where(subscription => subscription.WorkspaceId == workspaceId)
            .Where(subscription => subscription.CreatedAt <= candidate.OccurredAt);
        var fanOut = new NotificationSubscriptionFanOut(scopesByTaskId, subscriptionsThen);
        var subscribedUserIds = fanOut.Recipients(candidate.MatchRequest);
        var memberIds = context.WorkspaceUsers
            .Where(member => member.Workspace.Id == workspaceId)
            .Select(member => member.User.Id)
            .ToHashSet();
        var preferenceKey = PreferenceKeys.NotificationEvent(candidate.ActivityType);

        return candidate.AddressedUserIds
            .Concat(subscribedUserIds)
            .Distinct()
            .Where(userId => memberIds.Contains(userId) && userId != candidate.ActorUserId)
            .Where(userId => IsEnabled(context, userId, preferenceKey, workspaceId))
            .ToList();
    }

    private static bool IsEnabled(SeedContext context, string userId, string preferenceKey, int workspaceId)
    {
        var values = context.UserPreferences.Where(value => value.UserId == userId && value.Key == preferenceKey);

        return NotificationPreferences.IsEnabled(values, workspaceId);
    }

    // As get_task_scopes.sql reads them: soft-deleted scopes drop out, and a column only counts through a live board.
    private static Dictionary<int, TaskScopes> TaskScopesOf(SeedContext context)
    {
        var placementsByTask = context.TaskBoardGroups
            .Where(placement => !placement.BoardGroup!.IsDeleted && !placement.BoardGroup.Board!.IsDeleted)
            .ToLookup(placement => placement.ProjectTaskId);

        return context.Tasks.ToDictionary(task => task.Id, task =>
        {
            var placements = placementsByTask[task.Id].ToList();
            var isProjectLive = task.Project is { IsDeleted: false };
            var isSprintLive = task.Sprint is { IsDeleted: false };

            return new TaskScopes
            {
                ProjectId = isProjectLive ? task.ProjectId : null,
                SprintId = isSprintLive ? task.SprintId : null,
                BoardIds = placements.Select(placement => placement.BoardGroup!.BoardId).Distinct().ToList(),
                BoardGroupIds = placements.Select(placement => placement.BoardGroupId).ToList(),
            };
        });
    }
}
