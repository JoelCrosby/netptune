using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Events.Tasks;
using Netptune.Data.Contexts;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

public sealed class EventRecordSeeder : ISeeder
{
    private enum SprintMembership
    {
        None,
        Committed,
        AddedAfterStart,
        Planned,
    }

    private sealed record TaskStatuses(Status Initial, Status InProgress, Status Complete);

    private sealed class TaskHistory
    {
        public required SeedContext Context { get; init; }

        public required ProjectTask Task { get; init; }

        public required SprintMembership Membership { get; init; }

        public DateTime? JoinedSprintAt { get; init; }

        public required DateTime CreatedAt { get; init; }

        public required DateTime Latest { get; init; }

        public List<EventRecord> Events { get; } = [];

        public int FieldTransitionCount { get; set; }

        public SeedEventScope ScopeAt(DateTime occurredAt)
        {
            var isCommitted = Membership == SprintMembership.Committed;
            var hasJoinedSprint = JoinedSprintAt.HasValue && occurredAt >= JoinedSprintAt.Value;
            var isInSprint = isCommitted || hasJoinedSprint;

            return new SeedEventScope(Task.Project!.Id, isInSprint ? Task.Sprint!.Id : null);
        }

        public DateTime Clamp(DateTime occurredAt) => occurredAt > Latest ? Latest : occurredAt;

        public void AddTransition(FieldTransitionedPayload payload, string actorUserId, DateTime occurredAt)
        {
            var clamped = Clamp(occurredAt);
            var occurrence = new SeedEventOccurrence(actorUserId, clamped);
            var scope = ScopeAt(clamped);
            var record = SeedEvents.TaskFieldTransitioned(Context, Task, scope, occurrence, payload);

            Events.Add(record);
        }
    }

    public Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var latest = context.Now.AddMinutes(-5);
        var events = context.Tasks
            .SelectMany((task, taskIndex) => BuildTaskHistory(context, task, taskIndex, latest))
            .ToList();

        context.EventRecords.AddRange(events);

        return Task.CompletedTask;
    }

    private static List<EventRecord> BuildTaskHistory(
        SeedContext context,
        ProjectTask task,
        int taskIndex,
        DateTime latest)
    {
        var membership = MembershipOf(context, task);
        var createdAt = CreatedAt(context, task, membership, taskIndex);
        var history = new TaskHistory
        {
            Context = context,
            Task = task,
            Membership = membership,
            JoinedSprintAt = JoinedSprintAt(task, membership, createdAt),
            CreatedAt = createdAt,
            Latest = latest,
        };
        var statuses = StatusesFor(context, task);
        var ownerId = task.Owner!.Id;
        var assigneeIds = context.TaskAssignees
            .Where(assignee => assignee.ProjectTask == task)
            .Select(assignee => assignee.UserId)
            .ToList();
        var workerId = assigneeIds.FirstOrDefault() ?? ownerId;

        task.CreatedAt = createdAt;

        AddCreation(history, statuses.Initial, ownerId);
        AddAssignments(history, assigneeIds, ownerId);
        AddSprintTransition(history);
        AddStatusTransitions(context, history, statuses, workerId);
        AddDueDateTransition(history, ownerId);
        AddEstimateTransition(history, ownerId);
        AddPriorityTransition(history, ownerId);

        return history.Events.OrderBy(record => record.OccurredAt).ToList();
    }

    private static SprintMembership MembershipOf(SeedContext context, ProjectTask task)
    {
        var sprintStatus = task.Sprint?.Status;
        var isAddedAfterStart = context.TasksAddedAfterSprintStart.Contains(task);

        if (sprintStatus is null)
        {
            return SprintMembership.None;
        }

        if (isAddedAfterStart)
        {
            return SprintMembership.AddedAfterStart;
        }

        return sprintStatus == SprintStatus.Planning ? SprintMembership.Planned : SprintMembership.Committed;
    }

    private static DateTime CreatedAt(SeedContext context, ProjectTask task, SprintMembership membership, int taskIndex)
    {
        if (membership == SprintMembership.Committed)
        {
            var sprintTaskIndex = context.Tasks.Where(item => item.Sprint == task.Sprint).ToList().IndexOf(task);

            return SeedTimeline.CommittedTaskCreatedAt(task.Sprint!, sprintTaskIndex);
        }

        var isLongShelved = $"{task.Project!.Key}-{task.ProjectScopeId}" == SeedTimeline.LongShelvedSpike;
        var daysAgo = isLongShelved ? SeedTimeline.LongShelvedSpikeCreatedDaysAgo : 20 + taskIndex * 7 % 40;

        return context.Now.Date.AddDays(-daysAgo).AddHours(9 + taskIndex % 8);
    }

    private static DateTime? JoinedSprintAt(ProjectTask task, SprintMembership membership, DateTime createdAt)
    {
        return membership switch
        {
            SprintMembership.AddedAfterStart => SeedTimeline.AddedToSprintAt(task.Sprint!),
            SprintMembership.Planned => createdAt.AddDays(3),
            _ => null,
        };
    }

    private static TaskStatuses StatusesFor(SeedContext context, ProjectTask task)
    {
        var workspaceStatuses = context.Statuses
            .Where(status => status.Workspace == task.Workspace && status.EntityType == EntityType.Task)
            .ToList();
        var inProgress = workspaceStatuses.First(status => status.Category == StatusCategory.Active);
        var complete = workspaceStatuses.First(status => status.Category == StatusCategory.Done);

        return new TaskStatuses(task.Project!.DefaultStatus!, inProgress, complete);
    }

    private static void AddCreation(TaskHistory history, Status initialStatus, string ownerId)
    {
        var task = history.Task;
        var estimateIsSetLater = history.Membership == SprintMembership.None;
        var occurrence = new SeedEventOccurrence(ownerId, history.CreatedAt);
        var scope = history.ScopeAt(history.CreatedAt);
        var payload = new EntityCreatedPayload
        {
            Name = task.Name,
            StatusId = initialStatus.Id,
            StatusCategory = initialStatus.Category.ToString(),
            SprintId = scope.SprintId,
            EstimateType = estimateIsSetLater ? null : task.EstimateType?.ToString(),
            EstimateValue = estimateIsSetLater ? null : task.EstimateValue,
        };
        var record = SeedEvents.TaskCreated(history.Context, task, scope, occurrence, payload);

        history.Events.Add(record);
    }

    // The creator is never sent an assignment event for themselves, matching CreateTaskCommandHandler.
    private static void AddAssignments(TaskHistory history, List<string> assigneeIds, string ownerId)
    {
        var template = new FieldTransitionedPayload { Field = TaskAssigneeTransitions.Field };
        var addedUserIds = assigneeIds.Where(assigneeId => assigneeId != ownerId);
        var assignments = TaskAssigneeTransitions.Split(template, addedUserIds, []);
        var assignedAt = history.CreatedAt.AddMinutes(5);

        foreach (var assignment in assignments)
        {
            history.AddTransition(assignment, ownerId, assignedAt);
        }
    }

    private static void AddSprintTransition(TaskHistory history)
    {
        if (history.JoinedSprintAt is not { } joinedAt)
        {
            return;
        }

        var sprint = history.Task.Sprint!;
        var payload = new FieldTransitionedPayload
        {
            Field = TaskTransitionFields.For(TaskChangeField.Sprint),
            NewValue = sprint.Id.ToString(),
        };

        history.AddTransition(payload, sprint.Owner!.Id, joinedAt);
        history.FieldTransitionCount++;
    }

    private static void AddStatusTransitions(
        SeedContext context,
        TaskHistory history,
        TaskStatuses statuses,
        string workerId)
    {
        var path = history.Membership == SprintMembership.Committed
            ? SprintStatusPath(context, history.Task, statuses)
            : BacklogStatusPath(history, statuses);
        var previous = statuses.Initial;

        foreach (var (status, occurredAt) in path)
        {
            var payload = SeedEvents.StatusTransition(previous, status);

            history.AddTransition(payload, workerId, occurredAt);
            history.FieldTransitionCount++;
            previous = status;
        }
    }

    private static List<(Status Status, DateTime OccurredAt)> SprintStatusPath(
        SeedContext context,
        ProjectTask task,
        TaskStatuses statuses)
    {
        var sprint = task.Sprint!;
        var finalCategory = task.Status!.Category;
        var peers = context.Tasks
            .Where(item => item.Sprint == sprint && item.Status!.Category == finalCategory)
            .Where(item => !context.TasksAddedAfterSprintStart.Contains(item))
            .ToList();
        var peerIndex = peers.IndexOf(task);
        var progressAt = SeedTimeline.SprintProgressTime(sprint, peerIndex, peers.Count, context.Now);
        var startedAt = sprint.StartedAt!.Value;
        var halfwayTicks = Math.Max(1, (progressAt - startedAt).Ticks / 2);
        var pickedUpAt = startedAt.AddTicks(halfwayTicks);

        return finalCategory switch
        {
            StatusCategory.Done => [(statuses.InProgress, pickedUpAt), (task.Status, progressAt)],
            StatusCategory.Active => [(task.Status, progressAt)],
            _ => [],
        };
    }

    private static List<(Status Status, DateTime OccurredAt)> BacklogStatusPath(
        TaskHistory history,
        TaskStatuses statuses)
    {
        var finalStatus = history.Task.Status!;
        var createdAt = history.CreatedAt;
        var isUnchanged = finalStatus == statuses.Initial;

        if (isUnchanged)
        {
            return [];
        }

        return finalStatus.Category switch
        {
            StatusCategory.Backlog => [(finalStatus, createdAt.AddDays(1).AddHours(2))],
            StatusCategory.Active => [(finalStatus, createdAt.AddDays(2))],
            _ => [(statuses.InProgress, createdAt.AddDays(2)), (finalStatus, createdAt.AddDays(5).AddHours(3))],
        };
    }

    private static void AddDueDateTransition(TaskHistory history, string ownerId)
    {
        if (history.Task.DueDate is not { } dueDate)
        {
            return;
        }

        var isCommitted = history.Membership == SprintMembership.Committed;
        var occurredAt = isCommitted ? history.CreatedAt.AddHours(1) : history.CreatedAt.AddDays(1).AddMinutes(1);
        var payload = new FieldTransitionedPayload
        {
            Field = TaskTransitionFields.For(TaskChangeField.DueDate),
            NewValue = dueDate.ToString("yyyy-MM-dd"),
        };

        history.AddTransition(payload, ownerId, occurredAt);
        history.FieldTransitionCount++;
    }

    // Lands in the same five-minute window as the due date, so the activity tab shows one merged edit.
    private static void AddEstimateTransition(TaskHistory history, string ownerId)
    {
        var task = history.Task;
        var isBacklogTask = history.Membership == SprintMembership.None;
        var hasEstimate = task.EstimateType.HasValue && task.EstimateValue.HasValue;
        var shouldRecordEstimate = isBacklogTask && hasEstimate;

        if (!shouldRecordEstimate)
        {
            return;
        }

        var payload = new FieldTransitionedPayload
        {
            Field = TaskTransitionFields.For(TaskChangeField.Estimate),
            NewValue = task.EstimateType!.Value.ToString(),
            NewUnit = task.EstimateType.Value.ToString(),
            NewNumericValue = task.EstimateValue,
        };

        history.AddTransition(payload, ownerId, history.CreatedAt.AddDays(1).AddMinutes(3));
        history.FieldTransitionCount++;
    }

    private static void AddPriorityTransition(TaskHistory history, string ownerId)
    {
        var hasEnoughHistory = history.FieldTransitionCount >= 2;
        var priority = history.Task.Priority;
        var hasPriority = priority is not (null or TaskPriority.None);
        var shouldRecordPriority = hasPriority && !hasEnoughHistory;

        if (!shouldRecordPriority)
        {
            return;
        }

        var payload = new FieldTransitionedPayload
        {
            Field = TaskTransitionFields.For(TaskChangeField.Priority),
            NewValue = priority!.Value.ToString(),
        };

        history.AddTransition(payload, ownerId, history.CreatedAt.AddDays(1).AddMinutes(2));
        history.FieldTransitionCount++;
    }
}
