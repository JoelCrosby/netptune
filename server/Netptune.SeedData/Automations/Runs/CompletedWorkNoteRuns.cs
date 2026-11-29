using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;

using static Netptune.SeedData.Automations.Runs.AutomationRuns;

namespace Netptune.SeedData.Automations.Runs;

public sealed class CompletedWorkNoteRuns : IAutomationRunScenario
{
    public void Seed(SeedContext context, DateTime now)
    {
        var rule = context.AutomationRuleNamed(AutomationRuleCatalog.CompletedWorkNote);
        var complete = context.StatusByKey(rule.Workspace!, "complete");
        var action = ActionOf(rule, AutomationActionType.AddComment);
        var body = JsonUtils.ReadString(action.Config, "comment")!;
        var bot = BotOf(context, rule);
        var transitions = StatusTransitionsTo(context, complete, rule.ProjectId!.Value)
            .Where(transition => transition.Record.OccurredAt >= rule.CreatedAt);

        foreach (var transition in transitions)
        {
            var triggeredAt = transition.Record.OccurredAt.AddSeconds(3);
            var run = CreateRun(context, TaskChangedTrigger(rule, transition, triggeredAt));
            var result = run.ActionResults.Single();
            var comment = new Comment
            {
                Body = body,
                EntityId = transition.Task.Id,
                EntityType = EntityType.Task,
                Owner = bot,
                CreatedByUserId = bot.Id,
                WorkspaceId = transition.Task.WorkspaceId,
                CreatedAt = triggeredAt.AddSeconds(1),
            };

            Complete(result, AutomationActionResultStatus.Succeeded, null, triggeredAt);

            context.Comments.Add(comment);
            context.AutomationOutcomes.Add(new AutomationOutcome
            {
                Kind = AutomationOutcomeKind.Comment,
                Run = run,
                Result = result,
                Task = transition.Task,
                OccurredAt = comment.CreatedAt,
                Comment = comment,
            });
        }
    }
}
