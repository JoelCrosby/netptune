using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;

namespace Netptune.SeedData.Events;

public static class SeedTaskTimeline
{
    private static readonly string TaskSubjectType = EventEntityTypes.From(EntityType.Task);

    private static readonly HashSet<string> TaskEditKeys =
    [
        EventKeys.EntityCreated,
        EventKeys.EntityFieldTransitioned,
        EventKeys.EntityDeleted,
    ];

    public static List<EventRecord> EventsOf(SeedContext context, ProjectTask task)
    {
        var subjectId = task.Id.ToString();

        return context.EventRecords
            .Where(record => record.SubjectType == TaskSubjectType && record.SubjectId == subjectId)
            .ToList();
    }

    public static DateTime LastActivityAt(SeedContext context, ProjectTask task)
    {
        var events = EventsOf(context, task);

        return events.Count == 0 ? task.CreatedAt : events.Max(record => record.OccurredAt);
    }

    // When the task row itself last changed, which is what UpdatedAt holds once TaskUpdatedAtSeeder has run.
    // Comments and flags record events against the task without touching its row. Truncated to the microseconds
    // Postgres keeps, so a key built from it matches one built from the stored value.
    public static DateTime LastUpdatedAt(SeedContext context, ProjectTask task)
    {
        var edits = EventsOf(context, task).Where(record => TaskEditKeys.Contains(record.EventKey)).ToList();
        var lastEditAt = edits.Count == 0 ? task.CreatedAt : edits.Max(record => record.OccurredAt);

        return lastEditAt.AddTicks(-(lastEditAt.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
