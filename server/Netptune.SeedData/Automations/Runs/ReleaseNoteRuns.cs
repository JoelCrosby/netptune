using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Models.Automations;

using static Netptune.SeedData.Automations.Runs.AutomationRuns;

namespace Netptune.SeedData.Automations.Runs;

public sealed class ReleaseNoteRuns : IAutomationRunScenario
{
    private static readonly string[] ReleaseNoteTags = ["Feature", "Breaking-Change", "Security"];

    public void Seed(SeedContext context, DateTime now)
    {
        var rule = context.AutomationRuleNamed(AutomationRuleCatalog.ReleaseNotes);
        var workspace = rule.Workspace!;
        var createAction = ActionOf(rule, AutomationActionType.CreateTask);
        var completedSprints = context.Sprints
            .Where(sprint => sprint.Workspace == workspace && sprint.Status == SprintStatus.Completed)
            .ToList();

        foreach (var sprint in completedSprints)
        {
            var completion = context.EventRecords.SingleOrDefault(record => IsSprintCompletion(record, sprint));

            if (completion is null)
            {
                continue;
            }

            var tasks = context.Tasks
                .Where(task => task.Sprint == sprint && HasAnyTag(context, task, ReleaseNoteTags))
                .OrderBy(task => task.ProjectScopeId)
                .ToList();

            foreach (var (task, index) in tasks.Select((task, index) => (task, index)))
            {
                var triggeredAt = completion.OccurredAt.AddSeconds(5 + index);
                var trigger = new RunTrigger
                {
                    Rule = rule,
                    Task = task,
                    IdempotencyKey = $"rule:{rule.Id}:task:{task.Id}:sprint:{sprint.Id}:completed:{completion.EventId}",
                    TriggeredAt = triggeredAt,
                    CorrelationId = completion.EventId,
                    CausationEventId = completion.EventId,
                };
                var run = CreateRun(context, trigger);
                var result = ResultOf(run, createAction);
                var createdTask = CreateReleaseNoteTask(context, rule, createAction, task, triggeredAt);

                Complete(result, AutomationActionResultStatus.Succeeded, null, triggeredAt);

                context.AutomationOutcomes.Add(new AutomationOutcome
                {
                    Kind = AutomationOutcomeKind.TaskCreation,
                    Run = run,
                    Result = result,
                    Task = task,
                    OccurredAt = triggeredAt,
                    CreatedTask = createdTask,
                });
            }
        }
    }

    private static ProjectTask CreateReleaseNoteTask(
        SeedContext context,
        AutomationRule rule,
        AutomationAction action,
        ProjectTask source,
        DateTime createdAt)
    {
        var project = source.Project!;
        var bot = BotOf(context, rule);
        var statusId = JsonUtils.ReadInt(action.Config, "statusId");
        var status = context.Statuses.Single(item => item.Id == statusId);
        var nameTemplate = JsonUtils.ReadString(action.Config, "name")!;
        var descriptionTemplate = JsonUtils.ReadString(action.Config, "description")!;
        var tagNames = JsonUtils.ReadList<string>(action.Config, "addTags");
        var relationTypeId = JsonUtils.ReadInt(action.Config, "linkRelationTypeId");
        var task = new ProjectTask
        {
            Name = AutomationMessageTemplate.Render(nameTemplate, source, rule),
            Description = AutomationMessageTemplate.Render(descriptionTemplate, source, rule),
            Status = status,
            Priority = JsonUtils.ReadEnum<TaskPriority>(action.Config, "priority"),
            Owner = bot,
            CreatedByUserId = bot.Id,
            Project = project,
            ProjectScopeId = project.NextTaskScopeId,
            Workspace = project.Workspace,
            CreatedAt = createdAt,
        };
        var firstColumn = context.BoardGroups
            .Where(group => group.Board == context.DefaultBoardOf(project))
            .OrderBy(group => group.SortOrder)
            .First();
        var columnSortOrders = context.TaskBoardGroups
            .Where(placement => placement.BoardGroup == firstColumn)
            .Select(placement => placement.SortOrder)
            .ToList();
        var nextSortOrder = columnSortOrders.Count == 0 ? 0 : columnSortOrders.Max() + 1;
        var placement = new ProjectTaskInBoardGroup
        {
            ProjectTask = task,
            BoardGroup = firstColumn,
            SortOrder = nextSortOrder,
        };
        var tags = context.Tags
            .Where(tag => tag.Workspace == project.Workspace && tagNames.Contains(tag.Name))
            .Select(tag => new ProjectTaskTag { ProjectTask = task, Tag = tag })
            .ToList();
        var relation = new ProjectTaskRelation
        {
            WorkspaceId = project.WorkspaceId,
            RelationType = context.RelationTypes.Single(type => type.Id == relationTypeId),
            SourceTask = source,
            TargetTask = task,
        };

        project.NextTaskScopeId++;

        context.Tasks.Add(task);
        context.TaskBoardGroups.Add(placement);
        context.TaskTags.AddRange(tags);
        context.TaskRelations.Add(relation);

        return task;
    }

    private static bool IsSprintCompletion(EventRecord record, Sprint sprint)
    {
        var isLifecycle = record.EventKey == EventKeys.ScopeLifecycleTransitioned;
        var isSprintSubject = record.SubjectType == EventEntityTypes.From(EntityType.Sprint);
        var isThisSprint = isSprintSubject && record.SubjectId == sprint.Id.ToString();
        var isCompletion = JsonUtils.ReadString(record.Payload, "state") == "completed";

        return isLifecycle && isThisSprint && isCompletion;
    }

    private static bool HasAnyTag(SeedContext context, ProjectTask task, string[] tagNames)
    {
        return context.TaskTags.Any(taskTag => taskTag.ProjectTask == task && tagNames.Contains(taskTag.Tag!.Name));
    }
}
