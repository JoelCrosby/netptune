using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Events.Sprints;
using Netptune.Data.Contexts;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

public sealed class SprintReportingSeeder : ISeeder
{
    public Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var events = context.Sprints
            .Where(sprint => sprint.StartedAt.HasValue)
            .SelectMany(sprint => BuildSprintEvents(context, sprint))
            .ToList();

        context.EventRecords.AddRange(events);

        return Task.CompletedTask;
    }

    private static IEnumerable<EventRecord> BuildSprintEvents(SeedContext context, Sprint sprint)
    {
        var tasks = context.Tasks.Where(task => task.Sprint == sprint).ToList();
        var committedTasks = tasks.Where(task => !context.TasksAddedAfterSprintStart.Contains(task)).ToList();
        var lateTasks = tasks.Where(task => context.TasksAddedAfterSprintStart.Contains(task)).ToList();
        var todoStatus = FindStatus(context, sprint, StatusCategory.Todo);
        var doneStatus = FindStatus(context, sprint, StatusCategory.Done);
        var actorId = sprint.Owner?.Id ??
            throw new InvalidOperationException($"Sprint '{sprint.Name}' requires an owner");
        var startedAt = sprint.StartedAt!.Value;

        yield return CreateLifecycleEvent(context, sprint, committedTasks, todoStatus, actorId, startedAt, "started");

        foreach (var task in lateTasks)
        {
            var addedAt = SeedTimeline.AddedToSprintAt(sprint);
            var occurrence = new SeedEventOccurrence(actorId, addedAt);
            var member = SeedEvents.CommitmentMember(task, todoStatus);
            var payload = new ScopeMemberChangedPayload
            {
                Change = SprintMemberChanges.Added,
                MemberType = EventEntityTypes.From(EntityType.Task),
                MemberId = task.Id.ToString(),
                EstimateType = member.EstimateType,
                EstimateValue = member.EstimateValue,
                StatusId = member.StatusId,
                StatusCategory = member.StatusCategory,
            };

            yield return SeedEvents.SprintMemberChanged(context, sprint, occurrence, payload);
        }

        if (sprint.CompletedAt is { } completedAt)
        {
            yield return CreateLifecycleEvent(context, sprint, tasks, doneStatus, actorId, completedAt, "completed");
        }
    }

    private static EventRecord CreateLifecycleEvent(
        SeedContext context,
        Sprint sprint,
        IEnumerable<ProjectTask> tasks,
        Status commitmentStatus,
        string actorId,
        DateTime occurredAt,
        string state)
    {
        var sprintStarted = state == "started";
        var commitment = tasks.Select(task => SeedEvents.CommitmentMember(task, commitmentStatus)).ToList();
        var occurrence = new SeedEventOccurrence(actorId, occurredAt);
        var payload = new ScopeLifecyclePayload
        {
            State = state,
            PlannedStart = sprint.StartDate,
            PlannedEnd = sprint.EndDate,
            ActualStart = sprint.StartedAt,
            CompletedAt = sprintStarted ? null : sprint.CompletedAt,
            Commitment = commitment,
        };

        return SeedEvents.SprintLifecycle(context, sprint, occurrence, payload);
    }

    private static Status FindStatus(SeedContext context, Sprint sprint, StatusCategory category)
    {
        return context.Statuses.First(status =>
            status.Workspace == sprint.Workspace &&
            status.EntityType == EntityType.Task &&
            status.Category == category);
    }
}
