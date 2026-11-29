using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Automations;
using Netptune.SeedData.Events;

using static Netptune.SeedData.Automations.Runs.AutomationRuns;

namespace Netptune.SeedData.Automations.Runs;

// A person linking two tasks publishes a TaskRelationChangedMessage but writes no relation.changed row, so the
// event a run names as its cause is that message's id, which nothing on the ledger carries.
public sealed class BlockedEscalationRuns : IAutomationRunScenario
{
    private static readonly TimeSpan LinkedAfterLastActivity = TimeSpan.FromHours(4);

    public void Seed(SeedContext context, DateTime now)
    {
        var rule = context.AutomationRuleNamed(AutomationRuleCatalog.BlockedEscalation);
        var workspace = rule.Workspace!;
        var updateAction = ActionOf(rule, AutomationActionType.UpdateTask);
        var board = context.Boards.Single(item => item.Id == rule.BoardId);
        var bot = BotOf(context, rule);
        var blocksType = context.RelationTypes.Single(type => type.Workspace == workspace && type.Key == "blocks");
        var blockedTasks = context.TaskRelations
            .Where(relation => relation.RelationType == blocksType)
            .Where(relation => relation.TargetTask!.Project == board.Project)
            .Where(relation => relation.SourceTask!.Status!.Category != StatusCategory.Done)
            .Where(relation => relation.TargetTask!.Priority != TaskPriority.Critical)
            .ToList();

        foreach (var relation in blockedTasks)
        {
            var task = relation.TargetTask!;
            var linkedAt = LinkedAt(context, relation, now);
            var relationEventId = SeedGuids.Stable($"relation-changed/{relation.WorkspaceId}/{relation.Id}/added");
            var trigger = new RunTrigger
            {
                Rule = rule,
                Task = task,
                IdempotencyKey = $"rule:{rule.Id}:task:{task.Id}:dependency:{relationEventId}",
                TriggeredAt = linkedAt,
                CorrelationId = relationEventId,
                CausationEventId = relationEventId,
                InitiatingUserId = relation.SourceTask!.Owner!.Id,
            };
            var run = CreateRun(context, trigger);
            var result = ResultOf(run, updateAction);
            var alreadyHigh = task.Priority == TaskPriority.High;

            if (alreadyHigh)
            {
                Complete(result, AutomationActionResultStatus.Skipped, AutomationMessage.TaskAlreadyMatches, linkedAt);

                continue;
            }

            var previousPriority = task.Priority;

            task.Priority = TaskPriority.High;
            task.ModifiedByUserId = bot.Id;

            Complete(result, AutomationActionResultStatus.Succeeded, null, linkedAt);

            context.AutomationOutcomes.Add(new AutomationOutcome
            {
                Kind = AutomationOutcomeKind.PriorityChange,
                Run = run,
                Result = result,
                Task = task,
                OccurredAt = linkedAt,
                PreviousPriority = previousPriority,
            });
        }
    }

    // Relations keep no creation time, so the link is placed a little after both tasks last saw activity.
    private static DateTime LinkedAt(SeedContext context, ProjectTaskRelation relation, DateTime now)
    {
        var blockerActivityAt = SeedTaskTimeline.LastActivityAt(context, relation.SourceTask!);
        var taskActivityAt = SeedTaskTimeline.LastActivityAt(context, relation.TargetTask!);
        var latestActivityAt = blockerActivityAt > taskActivityAt ? blockerActivityAt : taskActivityAt;
        var linkedAt = latestActivityAt.Add(LinkedAfterLastActivity);

        return linkedAt < now ? linkedAt : now.AddHours(-2);
    }
}
