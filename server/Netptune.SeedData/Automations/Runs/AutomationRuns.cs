using System.Text.Json;

using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Events.Tasks;
using Netptune.Core.Models.Automations;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Automations.Runs;

// Runs and action results shaped as ActionPlanner and RunPersistenceService write them. Results are held by
// reference, since AutomationActionResult is a record and EF's fix-up re-adds it once its keys change its hash.
public static class AutomationRuns
{
    private static readonly string StatusField = TaskTransitionFields.For(TaskChangeField.Status);

    public static AutomationRun CreateRun(SeedContext context, RunTrigger trigger)
    {
        var rule = trigger.Rule;
        var task = trigger.Task;
        var executionUserId = rule.ExecutionUserId!;
        var runContext = new
        {
            taskId = task.Id,
            taskName = task.Name,
            ruleId = rule.Id,
            ruleName = rule.Name,
            correlationId = trigger.CorrelationId,
            causationEventId = trigger.CausationEventId,
            chainDepth = 0,
            initiatingUserId = trigger.InitiatingUserId,
            executionUserId,
        };
        var run = new AutomationRun
        {
            AutomationRule = rule,
            EntityType = EntityType.Task,
            EntityId = task.Id,
            TriggerType = rule.TriggerType,
            Status = AutomationRunStatus.Succeeded,
            IdempotencyKey = trigger.IdempotencyKey,
            OwnerId = executionUserId,
            CreatedByUserId = executionUserId,
            CreatedAt = trigger.TriggeredAt,
            UpdatedAt = trigger.TriggeredAt,
            Context = JsonSerializer.SerializeToDocument(runContext, JsonOptions.Default),
            ActionResults = new HashSet<AutomationActionResult>(ReferenceEqualityComparer.Instance),
        };
        var actions = rule.Actions.OrderBy(action => action.SortOrder).ToList();

        foreach (var action in actions)
        {
            run.ActionResults.Add(new AutomationActionResult
            {
                AutomationRun = run,
                AutomationActionId = action.Id,
                ActionType = action.Type,
                SortOrder = action.SortOrder,
                Status = AutomationActionResultStatus.Pending,
                IdempotencyKey = $"{trigger.IdempotencyKey}:action:{action.Id}",
                OwnerId = executionUserId,
                CreatedByUserId = executionUserId,
                CreatedAt = trigger.TriggeredAt,
                UpdatedAt = trigger.TriggeredAt,
            });
        }

        context.AutomationRuns.Add(run);

        return run;
    }

    public static void Complete(
        AutomationActionResult result,
        AutomationActionResultStatus status,
        AutomationMessage? message,
        DateTime startedAt)
    {
        var completedAt = startedAt.AddMilliseconds(180 + result.SortOrder * 40);

        result.Status = status;
        result.StartedAt = startedAt;
        result.CompletedAt = completedAt;
        result.UpdatedAt = completedAt;
        result.Message = message?.Text;
        result.MessageCode = message?.Code;
        result.MessageArguments = [.. message?.Arguments ?? []];
    }

    public static void FailUnauthorized(AutomationRun run, AutomationMessage failure, DateTime failedAt)
    {
        var skipped = AutomationMessage.NotRunWhileUnauthorized;

        run.Status = AutomationRunStatus.Failed;
        run.Message = failure.Text;
        run.MessageCode = failure.Code;
        run.MessageArguments = [.. failure.Arguments];

        foreach (var result in run.ActionResults)
        {
            result.Status = AutomationActionResultStatus.Skipped;
            result.CompletedAt = failedAt;
            result.Message = skipped.Text;
            result.MessageCode = skipped.Code;
            result.MessageArguments = [.. skipped.Arguments];
        }
    }

    public static void AddNotification(
        SeedContext context,
        AutomationRun run,
        AutomationAction action,
        ProjectTask task,
        List<string> recipientUserIds,
        DateTime notifiedAt)
    {
        var result = ResultOf(run, action);
        var hasAudience = recipientUserIds.Count > 0;

        if (!hasAudience)
        {
            Complete(result, AutomationActionResultStatus.Skipped, AutomationMessage.ActionNotExecutable, notifiedAt);

            return;
        }

        var template = JsonUtils.ReadString(action.Config, "message")!;
        var message = AutomationMessageTemplate.Render(template, task, run.AutomationRule);

        Complete(result, AutomationActionResultStatus.Succeeded, null, notifiedAt);

        context.AutomationOutcomes.Add(new AutomationOutcome
        {
            Kind = AutomationOutcomeKind.Notification,
            Run = run,
            Result = result,
            Task = task,
            OccurredAt = notifiedAt,
            Message = message,
            RecipientUserIds = recipientUserIds,
        });
    }

    public static Flag CreateFlag(AutomationRule rule, AutomationAction action, ProjectTask task, DateTime raisedAt)
    {
        return new Flag
        {
            Workspace = rule.Workspace,
            WorkspaceId = rule.WorkspaceId,
            EntityType = EntityType.Task,
            EntityId = task.Id,
            AutomationRuleId = rule.Id,
            Name = JsonUtils.ReadString(action.Config, "flagName")!,
            Description = JsonUtils.ReadString(action.Config, "flagDescription")!,
            OwnerId = rule.ExecutionUserId,
            CreatedByUserId = rule.ExecutionUserId,
            CreatedAt = raisedAt,
        };
    }

    public static RunTrigger TaskChangedTrigger(
        AutomationRule rule,
        SeedStatusTransition transition,
        DateTime triggeredAt)
    {
        var eventId = transition.Record.EventId;

        return new RunTrigger
        {
            Rule = rule,
            Task = transition.Task,
            IdempotencyKey = $"rule:{rule.Id}:task:{transition.Task.Id}:event:{eventId}",
            TriggeredAt = triggeredAt,
            CorrelationId = eventId,
            CausationEventId = eventId,
        };
    }

    public static JsonDocument TaskChangedContext(SeedStatusTransition transition, Status newStatus)
    {
        var record = transition.Record;
        var oldStatusId = JsonUtils.ReadString(record.Payload, "oldValue");
        var message = new TaskChangedMessage
        {
            EventId = record.EventId,
            OriginType = record.OriginType,
            CorrelationId = record.EventId,
            WorkspaceId = transition.Task.WorkspaceId,
            TaskId = transition.Task.Id,
            ActorUserId = record.ActorUserId!,
            Changes = [TaskFieldChange.Create(TaskChangeField.Status, oldStatusId, newStatus.Id)],
            OccurredAt = record.OccurredAt,
        };

        return JsonSerializer.SerializeToDocument(message, JsonOptions.Default);
    }

    public static List<SeedStatusTransition> StatusTransitionsTo(SeedContext context, Status status, int projectId)
    {
        var statusId = status.Id.ToString();
        var projectTasks = context.Tasks
            .Where(task => task.ProjectId == projectId)
            .ToDictionary(task => task.Id.ToString());

        return context.EventRecords
            .Where(record => IsStatusTransition(record) && JsonUtils.ReadString(record.Payload, "newValue") == statusId)
            .Where(record => projectTasks.ContainsKey(record.SubjectId!))
            .OrderBy(record => record.OccurredAt)
            .Select(record => new SeedStatusTransition(record, projectTasks[record.SubjectId!]))
            .ToList();
    }

    public static EventRecord? LastStatusTransition(SeedContext context, ProjectTask task, StatusCategory category)
    {
        var categoryName = category.ToString();

        return SeedTaskTimeline.EventsOf(context, task)
            .Where(IsStatusTransition)
            .Where(record => JsonUtils.ReadString(record.Payload, "newCategory") == categoryName)
            .MaxBy(record => record.OccurredAt);
    }

    public static bool WasOpenAt(SeedContext context, ProjectTask task, DateTime at)
    {
        var isDone = task.Status!.Category == StatusCategory.Done;
        var completion = LastStatusTransition(context, task, StatusCategory.Done);
        var completedByThen = completion is null || completion.OccurredAt <= at;
        var wasDoneAlready = isDone && completedByThen;

        return !wasDoneAlready;
    }

    public static AutomationAction ActionOf(AutomationRule rule, AutomationActionType type)
    {
        return rule.Actions.Single(action => action.Type == type);
    }

    public static AutomationActionResult ResultOf(AutomationRun run, AutomationAction action)
    {
        return run.ActionResults.Single(result => result.AutomationActionId == action.Id);
    }

    public static AppUser BotOf(SeedContext context, AutomationRule rule)
    {
        return context.ServiceAccountUsers.Single(user => user.Id == rule.ExecutionUserId);
    }

    public static string SystemId(ProjectTask task) => $"{task.Project!.Key}-{task.ProjectScopeId}";

    private static bool IsStatusTransition(EventRecord record)
    {
        var isFieldTransition = record.EventKey == EventKeys.EntityFieldTransitioned;

        return isFieldTransition && JsonUtils.ReadString(record.Payload, "field") == StatusField;
    }
}
