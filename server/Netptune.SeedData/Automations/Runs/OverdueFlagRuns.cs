using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Automations;

using static Netptune.SeedData.Automations.Runs.AutomationRuns;

namespace Netptune.SeedData.Automations.Runs;

public sealed class OverdueFlagRuns : IAutomationRunScenario
{
    // The Acme bot was disabled for a day while its owner rotated credentials, so these overdue checks failed.
    private static readonly HashSet<string> OverdueChecksWhileBotDisabled = ["PAT-9", "PAT-33"];

    private const string DismissedOverdueTask = "PAT-25";

    public void Seed(SeedContext context, DateTime now)
    {
        var rule = context.AutomationRuleNamed(AutomationRuleCatalog.OverdueFlag);
        var workspace = rule.Workspace!;
        var admin = context.MemberWithRole(workspace, WorkspaceRole.Admin);
        var flagAction = ActionOf(rule, AutomationActionType.FlagTask);
        var notifyAction = ActionOf(rule, AutomationActionType.NotifyTaskAssignees);
        var tasks = context.Tasks
            .Where(task => task.ProjectId == rule.ProjectId && task.DueDate.HasValue)
            .Select(task => (Task: task, CheckedAt: OverdueCheckTime(task.DueDate!.Value)))
            .Where(item => item.CheckedAt >= rule.CreatedAt && item.CheckedAt < now)
            .Where(item => WasOpenAt(context, item.Task, item.CheckedAt))
            .OrderBy(item => item.CheckedAt)
            .ThenBy(item => item.Task.ProjectScopeId)
            .ToList();

        foreach (var (task, checkedAt) in tasks)
        {
            var trigger = new RunTrigger
            {
                Rule = rule,
                Task = task,
                IdempotencyKey = $"rule:{rule.Id}:task:{task.Id}:due:{task.DueDate:yyyy-MM-dd}",
                TriggeredAt = checkedAt,
            };
            var run = CreateRun(context, trigger);
            var wasBotDisabled = OverdueChecksWhileBotDisabled.Contains(SystemId(task));

            if (wasBotDisabled)
            {
                FailUnauthorized(run, AutomationMessage.PrincipalDisabled, checkedAt);

                continue;
            }

            var flagResult = ResultOf(run, flagAction);
            var flag = CreateFlag(rule, flagAction, task, checkedAt);

            ResolveOverdueFlag(context, flag, admin, checkedAt);
            Complete(flagResult, AutomationActionResultStatus.Succeeded, null, checkedAt);

            context.Flags.Add(flag);
            context.AutomationOutcomes.Add(new AutomationOutcome
            {
                Kind = AutomationOutcomeKind.Flag,
                Run = run,
                Result = flagResult,
                Task = task,
                OccurredAt = checkedAt,
                Flag = flag,
            });

            var assigneeIds = context.TaskAssignees
                .Where(assignee => assignee.ProjectTask == task)
                .Select(assignee => assignee.UserId)
                .ToList();

            AddNotification(context, run, notifyAction, task, assigneeIds, checkedAt.AddSeconds(1));
        }
    }

    private static void ResolveOverdueFlag(SeedContext context, Flag flag, AppUser admin, DateTime raisedAt)
    {
        var task = context.Tasks.Single(item => item.Id == flag.EntityId);
        var completion = LastStatusTransition(context, task, StatusCategory.Done);
        var completedAfterFlag = task.Status!.Category == StatusCategory.Done && completion is not null;
        var isDismissed = SystemId(task) == DismissedOverdueTask;

        if (completedAfterFlag)
        {
            var resolvedAt = completion!.OccurredAt.AddMinutes(10);

            MarkResolved(flag, FlagResolutionType.Resolved, completion.ActorUserId!, resolvedAt);
        }
        else if (isDismissed)
        {
            MarkResolved(flag, FlagResolutionType.Dismissed, admin.Id, raisedAt.AddHours(3));
        }
    }

    private static void MarkResolved(Flag flag, FlagResolutionType resolution, string userId, DateTime resolvedAt)
    {
        flag.Resolution = resolution;
        flag.ResolvedAt = resolvedAt;
        flag.ResolvedByUserId = userId;
        flag.IsDeleted = true;
        flag.DeletedByUserId = userId;
        flag.UpdatedAt = resolvedAt;
    }

    private static DateTime OverdueCheckTime(DateOnly dueDate)
    {
        return dueDate.AddDays(1).ToDateTime(new TimeOnly(6, 0), DateTimeKind.Utc);
    }
}
