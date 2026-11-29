using System.Globalization;

using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Automations;
using Netptune.Core.Requests;
using Netptune.SeedData.Seeders;

namespace Netptune.SeedData.Automations;

public static class AutomationRuleCatalog
{
    public const string CompletedWorkNote = "Note completed Platform API work";
    public const string OverdueFlag = "Flag overdue Platform API work";
    public const string StaleWorkNudge = "Nudge admins about stale high-priority work";
    public const string BlockedEscalation = "Escalate blocked mobile work";
    public const string ReleaseNotes = "Release notes for customer-facing sprint work";
    public const string TriageNewWork = "Triage new work";
    public const string MissingDueDate = "Flag dashboard work with no due date";
    public const string AbandonedSpikes = "Clear out abandoned infrastructure spikes";

    public const int StaleAfterDays = 14;
    public const int SpikeDeletionDelayDays = 120;

    private const string CompletionComment =
        """
        Marked complete. If this changes the public API, add a line under **Unreleased** in `CHANGELOG.md`
        before the next deploy so the release notes pick it up.
        """;

    private const string ReleaseNotesDescription =
        """
        ## Problem

        [[task:{{task.key}}|{{task.name}}]] shipped in the sprint that just closed, and customers will notice it.

        ## Scope

        - Write the customer-facing release note for {{task.key}}
        - Link the relevant docs page, or note that one is still missing

        ## Acceptance criteria

        - [ ] Release note drafted in the shared changelog
        - [ ] Reviewed by the task owner
        """;

    public static List<AutomationRuleSeed> Build(SeedContext context)
    {
        var now = context.Now;
        var acme = context.WorkspaceBySlug("acme-corp");
        var startupHub = context.WorkspaceBySlug("startup-hub");
        var devops = context.WorkspaceBySlug("devops-platform");
        var acmeBot = SeedServiceAccounts.AutomationBotUserId(context, acme);
        var startupHubBot = SeedServiceAccounts.AutomationBotUserId(context, startupHub);
        var devopsBot = SeedServiceAccounts.AutomationBotUserId(context, devops);
        var complete = context.StatusByKey(acme, "complete");
        var acmeNew = context.StatusByKey(acme, "new");
        var unassigned = context.StatusByKey(acme, "un-assigned");
        var devopsInactive = context.StatusByKey(devops, "inactive");
        var relatesTo = context.RelationTypes.Single(type => type.Workspace == acme && type.Key == "relates-to");
        var mobileBoard = context.DefaultBoardOf(context.ProjectByKey("MOB"));
        var isComplete = All(Condition(TaskChangeField.Status, AutomationConditionOperator.Equals, Id(complete)));
        var isHighPriority = All(Condition(TaskChangeField.Priority, AutomationConditionOperator.Equals, nameof(TaskPriority.High)));
        var isNotCritical = All(Condition(TaskChangeField.Priority, AutomationConditionOperator.NotEquals, nameof(TaskPriority.Critical)));
        var isNew = All(Condition(TaskChangeField.Status, AutomationConditionOperator.Equals, Id(acmeNew)));
        var isInactive = All(Condition(TaskChangeField.Status, AutomationConditionOperator.Equals, Id(devopsInactive)));

        return
        [
            new AutomationRuleSeed
            {
                Workspace = acme,
                CreatedAt = now.AddDays(-35),
                Request = new AutomationRuleRequest
                {
                    Name = CompletedWorkNote,
                    ExecutionUserId = acmeBot,
                    ProjectId = context.ProjectByKey("PAT").Id,
                    Trigger = new AutomationTriggerRequest
                    {
                        Type = AutomationTriggerType.TaskChanged,
                        Fields = [TaskChangeField.Status],
                        ConditionGroup = isComplete,
                    },
                    Actions =
                    [
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.AddComment,
                            Comment = CompletionComment,
                        },
                    ],
                },
            },
            new AutomationRuleSeed
            {
                Workspace = acme,
                CreatedAt = now.AddDays(-12),
                Request = new AutomationRuleRequest
                {
                    Name = OverdueFlag,
                    ExecutionUserId = acmeBot,
                    ProjectId = context.ProjectByKey("PAT").Id,
                    Trigger = new AutomationTriggerRequest { Type = AutomationTriggerType.TaskOverdue },
                    Actions =
                    [
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.FlagTask,
                            FlagName = "Overdue",
                            FlagDescription = "Past its due date and still open. Re-plan it or move the date.",
                        },
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.NotifyTaskAssignees,
                            Message = "{{task.key}} is past its due date ({{task.dueDate}}).",
                            Recipients = [AutomationNotificationRecipient.Assignees],
                        },
                    ],
                },
            },
            new AutomationRuleSeed
            {
                Workspace = acme,
                CreatedAt = now.AddDays(-30),
                Request = new AutomationRuleRequest
                {
                    Name = StaleWorkNudge,
                    ExecutionUserId = acmeBot,
                    Trigger = new AutomationTriggerRequest
                    {
                        Type = AutomationTriggerType.TaskInactiveFor,
                        DurationDays = StaleAfterDays,
                        ConditionGroup = isHighPriority,
                    },
                    Actions =
                    [
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.NotifyTaskAssignees,
                            Message = "{{task.key}} is high priority but has had no activity for two weeks. Still on track?",
                            Recipients = [AutomationNotificationRecipient.WorkspaceRoles],
                            RecipientRoles = [WorkspaceRole.Admin],
                        },
                    ],
                },
            },
            new AutomationRuleSeed
            {
                Workspace = acme,
                CreatedAt = now.AddDays(-40),
                Request = new AutomationRuleRequest
                {
                    Name = BlockedEscalation,
                    ExecutionUserId = acmeBot,
                    BoardId = mobileBoard.Id,
                    Trigger = new AutomationTriggerRequest
                    {
                        Type = AutomationTriggerType.TaskBlocked,
                        ConditionGroup = isNotCritical,
                    },
                    Actions =
                    [
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.UpdateTask,
                            Priority = TaskPriority.High,
                        },
                    ],
                },
            },
            new AutomationRuleSeed
            {
                Workspace = acme,
                CreatedAt = now.AddDays(-40),
                Request = new AutomationRuleRequest
                {
                    Name = ReleaseNotes,
                    ExecutionUserId = acmeBot,
                    Trigger = new AutomationTriggerRequest
                    {
                        Type = AutomationTriggerType.SprintCompleted,
                        ConditionGroup = new AutomationConditionGroup
                        {
                            Operator = AutomationConditionGroupOperator.Any,
                            Conditions =
                            [
                                Condition(TaskChangeField.Tags, AutomationConditionOperator.Equals, "Feature"),
                                Condition(TaskChangeField.Tags, AutomationConditionOperator.Equals, "Breaking-Change"),
                                Condition(TaskChangeField.Tags, AutomationConditionOperator.Equals, "Security"),
                            ],
                        },
                    },
                    Actions =
                    [
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.CreateTask,
                            TaskName = "Release notes: {{task.name}}",
                            TaskDescription = ReleaseNotesDescription,
                            StatusId = acmeNew.Id,
                            Priority = TaskPriority.Medium,
                            AddTags = ["Documentation"],
                            LinkRelationTypeId = relatesTo.Id,
                        },
                    ],
                },
            },
            new AutomationRuleSeed
            {
                Workspace = acme,
                CreatedAt = now.AddDays(-8),
                Request = new AutomationRuleRequest
                {
                    Name = TriageNewWork,
                    ExecutionUserId = acmeBot,
                    Trigger = new AutomationTriggerRequest
                    {
                        Type = AutomationTriggerType.TaskCreated,
                        ConditionGroup = isNew,
                    },
                    Actions =
                    [
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.UpdateTask,
                            StatusId = unassigned.Id,
                            AddTags = [TagSeeder.TriageTagName],
                        },
                    ],
                },
            },
            new AutomationRuleSeed
            {
                Workspace = startupHub,
                CreatedAt = now.AddDays(-9),
                Request = new AutomationRuleRequest
                {
                    Name = MissingDueDate,
                    ExecutionUserId = startupHubBot,
                    ProjectId = context.ProjectByKey("DSH").Id,
                    Trigger = new AutomationTriggerRequest { Type = AutomationTriggerType.TaskHasNoDueDate },
                    Actions =
                    [
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.FlagTask,
                            FlagName = "No due date",
                            FlagDescription = "Open Dashboard work needs a target date before sprint planning.",
                        },
                    ],
                },
            },
            new AutomationRuleSeed
            {
                Workspace = devops,
                CreatedAt = now.AddDays(-180),
                Request = new AutomationRuleRequest
                {
                    Name = AbandonedSpikes,
                    ExecutionUserId = devopsBot,
                    ProjectId = context.ProjectByKey("INF").Id,
                    Trigger = new AutomationTriggerRequest
                    {
                        Type = AutomationTriggerType.TaskChanged,
                        Fields = [TaskChangeField.Status],
                        ConditionGroup = isInactive,
                    },
                    Actions =
                    [
                        new AutomationActionRequest
                        {
                            Type = AutomationActionType.DeleteTask,
                            DelayAmount = SpikeDeletionDelayDays,
                            DelayUnit = AutomationDelayUnit.Days,
                        },
                    ],
                },
            },
        ];
    }

    private static AutomationConditionGroup All(params AutomationFieldCondition[] conditions)
    {
        return new AutomationConditionGroup
        {
            Operator = AutomationConditionGroupOperator.All,
            Conditions = [.. conditions],
        };
    }

    private static AutomationFieldCondition Condition(
        TaskChangeField field,
        AutomationConditionOperator conditionOperator,
        string value)
    {
        return new AutomationFieldCondition { Field = field, Operator = conditionOperator, Value = value };
    }

    private static string Id(Status status) => status.Id.ToString(CultureInfo.InvariantCulture);
}
