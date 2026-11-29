using System.Text.Json;

using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Models.Activity;
using Netptune.Data.Contexts;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

// Projects the seeded ledger into activity entries the way ActivityHandler would. Live projection merges by
// the time it runs, which would fold a task's whole seeded history into one entry, so the merge windows are
// bucketed by OccurredAt here instead.
public sealed class EventActivitySeeder : ISeeder
{
    private static readonly ActivityMergeOptions Merge = new();

    private sealed record ProjectedEvent(ActivityEvent Event, EventRecord Record, ActivityAncestors Ancestors);

    private sealed record EntryKey
    {
        public required int WorkspaceId { get; init; }

        public required EntityType EntityType { get; init; }

        public required int EntityId { get; init; }

        public string? UserId { get; init; }

        public required string Agent { get; init; }
    }

    private sealed record OpenEntry(long Bucket, List<ProjectedEvent> Items);

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var projected = await Project(context, ct);
        var entries = BuildEntries(context, projected)
            .OrderBy(entry => entry.FirstOccurredAt)
            .ThenBy(entry => entry.LastEventRecordId)
            .ToList();

        context.ActivityEntries.AddRange(entries);

        await dbContext.ActivityEntries.AddRangeAsync(entries, ct);
    }

    public static bool IsProjectable(EventRecord record)
    {
        return SeedActivityProjection.TryBuildFromLedger(record, out _);
    }

    private static async Task<List<ProjectedEvent>> Project(SeedContext context, CancellationToken ct)
    {
        var ancestorRepository = new SeedAncestorRepository(context);
        var records = context.EventRecords
            .OrderBy(record => record.OccurredAt)
            .ThenBy(record => record.Id);
        var projected = new List<ProjectedEvent>();

        foreach (var record in records)
        {
            var isProjectable = SeedActivityProjection.TryBuildFromLedger(record, out var activity);

            if (!isProjectable)
            {
                continue;
            }

            var ancestors = await ActivityAncestorResolver.Resolve(
                ancestorRepository,
                activity.EntityType,
                activity.EntityId!.Value,
                ct);

            projected.Add(new ProjectedEvent(activity, record, ancestors));
        }

        return projected;
    }

    private static List<ActivityEntry> BuildEntries(SeedContext context, List<ProjectedEvent> projected)
    {
        var entries = new List<ActivityEntry>();
        var openEntries = new Dictionary<EntryKey, OpenEntry>();

        foreach (var item in projected)
        {
            CloseOtherUsersEntries(context, item, openEntries, entries);

            var isMergeable = Merge.IsMergeable(item.Event.Type);

            if (!isMergeable)
            {
                entries.Add(BuildEntry(context, [item], mergeable: false));

                continue;
            }

            var key = KeyFor(item);
            var bucket = BucketOf(item);
            var hasOpenEntry = openEntries.TryGetValue(key, out var openEntry);
            var continuesOpenEntry = hasOpenEntry && openEntry!.Bucket == bucket;

            if (continuesOpenEntry)
            {
                openEntry!.Items.Add(item);

                continue;
            }

            if (hasOpenEntry)
            {
                entries.Add(BuildEntry(context, openEntry!.Items, mergeable: true));
            }

            openEntries[key] = new OpenEntry(bucket, [item]);
        }

        var remainingEntries = openEntries.Values.Select(entry => BuildEntry(context, entry.Items, mergeable: true));

        entries.AddRange(remainingEntries);

        return entries;
    }

    // ActivityHandler expires other users' open entries on the entity before projecting, so A, B, A within one
    // window leaves A with two entries rather than one.
    private static void CloseOtherUsersEntries(
        SeedContext context,
        ProjectedEvent item,
        Dictionary<EntryKey, OpenEntry> openEntries,
        List<ActivityEntry> entries)
    {
        var userId = item.Event.UserId;

        if (userId is null)
        {
            return;
        }

        var otherUsersKeys = openEntries.Keys
            .Where(key => IsSameEntity(key, item.Event) && key.UserId != userId)
            .ToList();

        foreach (var key in otherUsersKeys)
        {
            entries.Add(BuildEntry(context, openEntries[key].Items, mergeable: true));
            openEntries.Remove(key);
        }
    }

    private static bool IsSameEntity(EntryKey key, ActivityEvent activity)
    {
        var isSameWorkspace = key.WorkspaceId == activity.WorkspaceId;
        var isSameEntity = key.EntityType == activity.EntityType && key.EntityId == activity.EntityId;

        return isSameWorkspace && isSameEntity;
    }

    private static EntryKey KeyFor(ProjectedEvent item)
    {
        var activity = item.Event;

        return new EntryKey
        {
            WorkspaceId = activity.WorkspaceId,
            EntityType = activity.EntityType,
            EntityId = activity.EntityId!.Value,
            UserId = activity.UserId,
            Agent = activity.Agent ?? string.Empty,
        };
    }

    private static long BucketOf(ProjectedEvent item)
    {
        return item.Record.OccurredAt.Ticks / Merge.WindowDuration.Ticks;
    }

    private static ActivityEntry BuildEntry(SeedContext context, List<ProjectedEvent> items, bool mergeable)
    {
        var first = items[0];
        var last = items[^1];
        var events = items.Select(item => item.Event).ToList();
        var workspace = context.Workspaces.Single(workspace => workspace.Id == first.Event.WorkspaceId);
        var ancestors = last.Ancestors;
        var types = events.Select(activity => activity.Type).Distinct().ToList();
        var activityType = types.Count == 1 ? types[0] : ActivityType.Modify;
        var windowExpiresAt = mergeable ? last.Record.OccurredAt.Add(Merge.WindowDuration) : last.Record.OccurredAt;
        var meta = mergeable
            ? JsonDocument.Parse(ActivityEntryMeta.Build(events))
            : JsonDocument.Parse(first.Record.Payload.RootElement.GetRawText());
        var actorId = first.Event.UserId;

        return new ActivityEntry
        {
            WorkspaceId = workspace.Id,
            Workspace = workspace,
            WorkspaceSlug = ancestors.WorkspaceKey,
            EntityType = first.Event.EntityType,
            EntityId = first.Event.EntityId!.Value,
            UserId = actorId,
            Agent = first.Event.Agent ?? string.Empty,
            ActivityType = activityType,
            ChangedFields = ActivityEntryMeta.ChangedFields(events),
            Meta = meta,
            LastEventRecordId = last.Record.Id,
            FirstOccurredAt = first.Record.OccurredAt,
            LastOccurredAt = last.Record.OccurredAt,
            RevisionCount = items.Count,
            IsOpen = false,
            WindowExpiresAt = windowExpiresAt,
            NotifiedAt = windowExpiresAt,
            ProjectId = ancestors.ProjectId,
            ProjectSlug = ancestors.ProjectKey,
            BoardId = ancestors.BoardId,
            BoardSlug = ancestors.BoardKey,
            BoardGroupId = ancestors.BoardGroupId,
            TaskId = ancestors.TaskId,
            CreatedAt = first.Record.OccurredAt,
            CreatedByUserId = actorId,
            OwnerId = actorId,
        };
    }
}
