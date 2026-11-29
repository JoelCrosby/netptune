using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Automations;

using static Netptune.SeedData.Automations.Runs.AutomationRuns;

namespace Netptune.SeedData.Automations.Runs;

// DeleteTaskHandler schedules a delayed delete rather than deleting, and ScheduledDeleteTaskHandler soft-deletes
// the task once the delay has passed with the task still in the status it was scheduled in. The delay is long
// enough that the pending delete falls months after any seed, so a kept volume does not lose the task soon.
public sealed class AbandonedSpikeRuns : IAutomationRunScenario
{
    public void Seed(SeedContext context, DateTime now)
    {
        var rule = context.AutomationRuleNamed(AutomationRuleCatalog.AbandonedSpikes);
        var inactive = context.StatusByKey(rule.Workspace!, "inactive");
        var deleteAction = ActionOf(rule, AutomationActionType.DeleteTask);
        var bot = BotOf(context, rule);
        var delay = TimeSpan.FromDays(AutomationRuleCatalog.SpikeDeletionDelayDays);
        var transitions = StatusTransitionsTo(context, inactive, rule.ProjectId!.Value)
            .Where(transition => transition.Record.OccurredAt >= rule.CreatedAt);

        foreach (var transition in transitions)
        {
            var task = transition.Task;
            var triggeredAt = transition.Record.OccurredAt.AddSeconds(3);
            var trigger = TaskChangedTrigger(rule, transition, triggeredAt);
            var run = CreateRun(context, trigger);
            var result = ResultOf(run, deleteAction);
            var executeAt = triggeredAt.Add(delay);
            var isDue = executeAt <= now;
            var scheduledAction = new ScheduledAutomationAction
            {
                AutomationRule = rule,
                AutomationAction = deleteAction,
                Task = task,
                ActionType = AutomationActionType.DeleteTask,
                Status = ScheduledAutomationActionStatus.Pending,
                ExpectedStatusId = task.StatusId,
                ExecuteAt = executeAt,
                IdempotencyKey = $"{trigger.IdempotencyKey}:action:{deleteAction.Id}",
                TriggerContext = TaskChangedContext(transition, inactive),
                OwnerId = bot.Id,
                CreatedByUserId = bot.Id,
                CreatedAt = triggeredAt,
            };

            if (isDue)
            {
                var processedAt = executeAt.AddMinutes(4);

                scheduledAction.Status = ScheduledAutomationActionStatus.Completed;
                scheduledAction.ProcessedAt = processedAt;
                scheduledAction.AttemptCount = 1;
                scheduledAction.UpdatedAt = processedAt;
                task.Delete(bot.Id);
            }

            Complete(result, AutomationActionResultStatus.Scheduled, AutomationMessage.DeleteScheduled, triggeredAt);

            context.ScheduledAutomationActions.Add(scheduledAction);
            context.AutomationOutcomes.Add(new AutomationOutcome
            {
                Kind = AutomationOutcomeKind.ScheduledDeletion,
                Run = run,
                Result = result,
                Task = task,
                OccurredAt = triggeredAt,
                ScheduledAction = scheduledAction,
            });
        }
    }
}
