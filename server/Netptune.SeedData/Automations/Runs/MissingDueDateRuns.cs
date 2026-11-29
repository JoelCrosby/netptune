using Netptune.Core.Enums;

using static Netptune.SeedData.Automations.Runs.AutomationRuns;

namespace Netptune.SeedData.Automations.Runs;

public sealed class MissingDueDateRuns : IAutomationRunScenario
{
    public void Seed(SeedContext context, DateTime now)
    {
        var rule = context.AutomationRuleNamed(AutomationRuleCatalog.MissingDueDate);
        var flagAction = ActionOf(rule, AutomationActionType.FlagTask);
        var firstPassAt = rule.CreatedAt.AddHours(1);
        var tasks = context.Tasks
            .Where(task => task.ProjectId == rule.ProjectId && task.DueDate == null)
            .Where(task => task.Status!.Category != StatusCategory.Done)
            .OrderBy(task => task.ProjectScopeId)
            .ToList();

        foreach (var (task, index) in tasks.Select((task, index) => (task, index)))
        {
            var triggeredAt = firstPassAt.AddSeconds(index);
            var trigger = new RunTrigger
            {
                Rule = rule,
                Task = task,
                IdempotencyKey = $"rule:{rule.Id}:task:{task.Id}:missing-due-date",
                TriggeredAt = triggeredAt,
            };
            var run = CreateRun(context, trigger);
            var result = ResultOf(run, flagAction);
            var flag = CreateFlag(rule, flagAction, task, triggeredAt);

            Complete(result, AutomationActionResultStatus.Succeeded, null, triggeredAt);

            context.Flags.Add(flag);
            context.AutomationOutcomes.Add(new AutomationOutcome
            {
                Kind = AutomationOutcomeKind.Flag,
                Run = run,
                Result = result,
                Task = task,
                OccurredAt = triggeredAt,
                Flag = flag,
            });
        }
    }
}
