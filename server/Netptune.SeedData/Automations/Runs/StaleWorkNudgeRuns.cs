using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.SeedData.Events;

using static Netptune.SeedData.Automations.Runs.AutomationRuns;

namespace Netptune.SeedData.Automations.Runs;

// InactiveTaskRuleMatcher keys a run by the task's UpdatedAt, and TaskUpdatedAtSeeder leaves UpdatedAt at the
// task's last edit, so a live sweep after seeding finds these runs already done rather than nudging again. The
// key is formatted as the matcher sees the value: Npgsql's legacy timestamp mode reads it back without a kind.
public sealed class StaleWorkNudgeRuns : IAutomationRunScenario
{
    private const int StaleNudgeLimit = 6;

    public void Seed(SeedContext context, DateTime now)
    {
        var rule = context.AutomationRuleNamed(AutomationRuleCatalog.StaleWorkNudge);
        var workspace = rule.Workspace!;
        var notifyAction = ActionOf(rule, AutomationActionType.NotifyTaskAssignees);
        var adminIds = context.WorkspaceUsers
            .Where(member => member.Workspace == workspace && member.Role == WorkspaceRole.Admin)
            .Select(member => member.User.Id)
            .ToList();
        var staleAfterDays = AutomationRuleCatalog.StaleAfterDays;
        var candidates = context.Tasks
            .Where(task => task.Workspace == workspace)
            .Where(task => task.Status!.Category != StatusCategory.Done && task.Priority == TaskPriority.High)
            .Select(task => (Task: task, UpdatedAt: SeedTaskTimeline.LastUpdatedAt(context, task)))
            .Select(item => (item.Task, item.UpdatedAt, TriggeredAt: item.UpdatedAt.AddDays(staleAfterDays)))
            .Where(item => item.TriggeredAt >= rule.CreatedAt && item.TriggeredAt < now)
            .OrderBy(item => item.TriggeredAt)
            .Take(StaleNudgeLimit)
            .ToList();

        foreach (var (task, updatedAt, triggeredAt) in candidates)
        {
            var storedUpdatedAt = DateTime.SpecifyKind(updatedAt, DateTimeKind.Unspecified);
            var trigger = new RunTrigger
            {
                Rule = rule,
                Task = task,
                IdempotencyKey = $"rule:{rule.Id}:task:{task.Id}:inactive:{storedUpdatedAt:O}",
                TriggeredAt = triggeredAt,
            };
            var run = CreateRun(context, trigger);

            AddNotification(context, run, notifyAction, task, adminIds, triggeredAt);
        }
    }
}
