using System.Text.Json;

using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Events.Tasks;
using Netptune.Data.Contexts;
using Netptune.SeedData.Automations;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

public sealed class AutomationEffectSeeder : ISeeder
{
    private const int AutomationChainDepth = 1;

    public Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var events = new List<EventRecord>();
        var notifications = new List<Notification>();
        var readBefore = context.Now.AddDays(-7);

        foreach (var outcome in context.AutomationOutcomes)
        {
            var bot = context.ServiceAccountUsers.Single(user => user.Id == outcome.Run.CreatedByUserId);
            var occurrence = new SeedEventOccurrence(bot.Id, outcome.OccurredAt, EventOriginType.Automation);

            switch (outcome.Kind)
            {
                case AutomationOutcomeKind.Comment:
                    events.Add(SeedEvents.CommentCreated(context, outcome.Comment!, [], EventOriginType.Automation));
                    outcome.Result.Output = Output(new { commentId = outcome.Comment!.Id });
                    break;
                case AutomationOutcomeKind.Notification:
                    var notificationEvent = SeedEvents.AutomationNotification(
                        context,
                        outcome.Task,
                        outcome.Run.AutomationRule,
                        outcome.Message!,
                        occurrence);

                    events.Add(notificationEvent);
                    notifications.AddRange(Notifications(outcome, notificationEvent, readBefore));
                    outcome.Result.Output = Output(new { notificationCount = outcome.RecipientUserIds.Count });
                    break;
                case AutomationOutcomeKind.Flag:
                    events.AddRange(FlagEvents(context, outcome.Flag!, occurrence));
                    break;
                case AutomationOutcomeKind.PriorityChange:
                    events.Add(PriorityTransition(context, outcome, occurrence));
                    outcome.Result.Output = Output(new { changedFields = new[] { nameof(TaskChangeField.Priority) } });
                    break;
                case AutomationOutcomeKind.TaskCreation:
                    events.Add(TaskCreated(context, outcome.CreatedTask!, occurrence));
                    outcome.Result.Output = TaskCreationOutput(outcome.CreatedTask!);
                    break;
                case AutomationOutcomeKind.ScheduledDeletion:
                    events.AddRange(DeletionEvents(context, outcome.ScheduledAction!, bot));
                    outcome.Result.Output = Output(new { executeAt = outcome.ScheduledAction!.ExecuteAt });
                    break;
            }
        }

        context.EventRecords.AddRange(events);
        context.Notifications.AddRange(notifications);

        return Task.CompletedTask;
    }

    private static IEnumerable<Notification> Notifications(
        AutomationOutcome outcome,
        EventRecord notificationEvent,
        DateTime readBefore)
    {
        var isRead = outcome.OccurredAt < readBefore;
        var actorId = notificationEvent.ActorUserId!;

        return outcome.RecipientUserIds.Select(userId => new Notification
        {
            EventRecord = notificationEvent,
            UserId = userId,
            IsRead = isRead,
            WorkspaceId = outcome.Task.WorkspaceId,
            EntityType = EntityType.Task,
            ActivityType = ActivityType.AutomationNotification,
            CreatedAt = outcome.OccurredAt,
            CreatedByUserId = actorId,
            OwnerId = actorId,
        });
    }

    private static IEnumerable<EventRecord> FlagEvents(SeedContext context, Flag flag, SeedEventOccurrence raised)
    {
        yield return SeedEvents.FlagRaised(context, flag, raised);

        if (flag.Resolution.HasValue)
        {
            var resolved = new SeedEventOccurrence(flag.ResolvedByUserId!, flag.ResolvedAt!.Value);

            yield return SeedEvents.FlagResolutionRecorded(context, flag, resolved);
        }
    }

    private static IEnumerable<EventRecord> DeletionEvents(
        SeedContext context,
        ScheduledAutomationAction scheduledAction,
        AppUser bot)
    {
        var isCompleted = scheduledAction.Status == ScheduledAutomationActionStatus.Completed;

        if (isCompleted)
        {
            var deletedAt = scheduledAction.ProcessedAt!.Value;
            var deleted = new SeedEventOccurrence(bot.Id, deletedAt, EventOriginType.Automation);

            yield return SeedEvents.TaskDeleted(context, scheduledAction.Task, deleted);
        }
    }

    // TaskMutationPipeline records an automation's edit as the usual field transition, carrying the rule and run.
    private static EventRecord PriorityTransition(
        SeedContext context,
        AutomationOutcome outcome,
        SeedEventOccurrence occurrence)
    {
        var task = outcome.Task;
        var sprint = task.Sprint;
        var sprintHadStarted = sprint?.StartedAt is { } startedAt && startedAt <= outcome.OccurredAt;
        var scope = new SeedEventScope(task.ProjectId!.Value, sprintHadStarted ? sprint!.Id : null);
        var payload = new FieldTransitionedPayload
        {
            Field = TaskTransitionFields.For(TaskChangeField.Priority),
            OriginType = EventOriginType.Automation,
            AutomationRuleId = outcome.Run.AutomationRuleId,
            AutomationRunId = outcome.Run.Id,
            ChainDepth = AutomationChainDepth,
            OldValue = outcome.PreviousPriority?.ToString(),
            NewValue = task.Priority?.ToString(),
        };

        return SeedEvents.TaskFieldTransitioned(context, task, scope, occurrence, payload);
    }

    private static EventRecord TaskCreated(SeedContext context, ProjectTask task, SeedEventOccurrence occurrence)
    {
        var payload = new EntityCreatedPayload
        {
            Name = task.Name,
            StatusId = task.StatusId,
            StatusCategory = task.Status!.Category.ToString(),
        };

        var scope = new SeedEventScope(task.ProjectId!.Value, null);

        return SeedEvents.TaskCreated(context, task, scope, occurrence, payload);
    }

    private static JsonDocument TaskCreationOutput(ProjectTask createdTask)
    {
        var createdTaskKey = $"{createdTask.Project!.Key}-{createdTask.ProjectScopeId}";

        return Output(new { createdTaskId = createdTask.Id, createdTaskKey });
    }

    private static JsonDocument Output<TOutput>(TOutput output)
    {
        return JsonSerializer.SerializeToDocument(output, JsonOptions.Default);
    }
}
