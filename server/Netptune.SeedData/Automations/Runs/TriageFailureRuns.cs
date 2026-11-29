using Netptune.Automation.Configuration;
using Netptune.Core.Authorization;
using Netptune.Core.Models.Automations;

using static Netptune.SeedData.Automations.Runs.AutomationRuns;

namespace Netptune.SeedData.Automations.Runs;

// An admin ran the rule by hand over the New backlog before its bot had tags.assign, so every run failed and the
// circuit breaker turned the rule off. The bot was granted the permission afterwards; nobody re-enabled the rule.
public sealed class TriageFailureRuns : IAutomationRunScenario
{
    private const int TriageRunCount = 20;

    public void Seed(SeedContext context, DateTime now)
    {
        var rule = context.AutomationRuleNamed(AutomationRuleCatalog.TriageNewWork);
        var workspace = rule.Workspace!;
        var newStatus = context.StatusByKey(workspace, "new");
        var admin = context.MemberWithRole(workspace, WorkspaceRole.Admin);
        var manualRunToken = SeedGuids.Stable($"manual-run/{rule.Id}");
        var startedAt = now.Date.AddDays(-6).AddHours(14).AddMinutes(20);
        var tasks = context.Tasks
            .Where(task => task.Workspace == workspace && task.Status == newStatus)
            .OrderBy(task => task.ProjectId)
            .ThenBy(task => task.ProjectScopeId)
            .Take(TriageRunCount)
            .ToList();

        foreach (var (task, index) in tasks.Select((task, index) => (task, index)))
        {
            var triggeredAt = startedAt.AddSeconds(index * 2);
            var trigger = new RunTrigger
            {
                Rule = rule,
                Task = task,
                IdempotencyKey = $"rule:{rule.Id}:task:{task.Id}:manual:{manualRunToken}",
                TriggeredAt = triggeredAt,
                CorrelationId = manualRunToken,
                InitiatingUserId = admin.Id,
            };
            var run = CreateRun(context, trigger);

            FailUnauthorized(run, AutomationMessage.PrincipalLacksPermissions, triggeredAt);
        }

        var window = new LimitsOptions().Window;
        var reason = AutomationMessage.DisabledAfterFailures(tasks.Count, window);

        rule.IsEnabled = false;
        rule.AutoDisabledAt = startedAt.AddSeconds(tasks.Count * 2 + 30);
        rule.AutoDisabledReason = reason.Text;
        rule.AutoDisabledReasonCode = reason.Code;
        rule.AutoDisabledReasonArguments = [.. reason.Arguments];
    }
}
