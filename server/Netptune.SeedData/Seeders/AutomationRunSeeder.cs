using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Data.Contexts;
using Netptune.SeedData.Automations;
using Netptune.SeedData.Automations.Runs;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

public sealed class AutomationRunSeeder : ISeeder
{
    private static readonly IAutomationRunScenario[] Scenarios =
    [
        new CompletedWorkNoteRuns(),
        new OverdueFlagRuns(),
        new StaleWorkNudgeRuns(),
        new BlockedEscalationRuns(),
        new TriageFailureRuns(),
        new ReleaseNoteRuns(),
        new MissingDueDateRuns(),
        new AbandonedSpikeRuns(),
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var now = context.Now;

        foreach (var scenario in Scenarios)
        {
            scenario.Seed(context, now);
        }

        var comments = OutcomeRows(context, outcome => outcome.Comment);
        var createdTasks = OutcomeRows(context, outcome => outcome.CreatedTask)
            .ToHashSet<ProjectTask>(ReferenceEqualityComparer.Instance);
        var createdPlacements = context.TaskBoardGroups
            .Where(placement => createdTasks.Contains(placement.ProjectTask!));
        var createdTags = context.TaskTags.Where(taskTag => createdTasks.Contains(taskTag.ProjectTask!));
        var createdRelations = context.TaskRelations.Where(relation => createdTasks.Contains(relation.TargetTask!));
        var disabledEvents = context.AutomationRules
            .Where(rule => rule.AutoDisabledAt.HasValue)
            .Select(rule => AutoDisabledEvent(context, rule))
            .ToList();

        context.EventRecords.AddRange(disabledEvents);

        await dbContext.AutomationRuns.AddRangeAsync(context.AutomationRuns, ct);
        await dbContext.Flags.AddRangeAsync(context.Flags, ct);
        await dbContext.ScheduledAutomationActions.AddRangeAsync(context.ScheduledAutomationActions, ct);
        await dbContext.Comments.AddRangeAsync(comments, ct);
        await dbContext.ProjectTasks.AddRangeAsync(createdTasks, ct);
        await dbContext.ProjectTaskInBoardGroups.AddRangeAsync(createdPlacements, ct);
        await dbContext.ProjectTaskTags.AddRangeAsync(createdTags, ct);
        await dbContext.ProjectTaskRelations.AddRangeAsync(createdRelations, ct);
    }

    private static EventRecord AutoDisabledEvent(SeedContext context, AutomationRule rule)
    {
        var bot = AutomationRuns.BotOf(context, rule);
        var occurrence = new SeedEventOccurrence(bot.Id, rule.AutoDisabledAt!.Value, EventOriginType.System);

        return SeedEvents.AutomationRuleAutoDisabled(context, rule, occurrence);
    }

    private static List<T> OutcomeRows<T>(SeedContext context, Func<AutomationOutcome, T?> select) where T : class
    {
        return context.AutomationOutcomes
            .Select(select)
            .Where(row => row is not null)
            .Select(row => row!)
            .ToList();
    }
}
