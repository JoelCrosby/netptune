using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Models.ProjectTasks;
using Netptune.Core.Requests;
using Netptune.Core.Services.Ai;
using Netptune.Handlers.Statuses.Queries;
using Netptune.Handlers.Users.Queries;

namespace Netptune.Ai.Tools;

public sealed class CreateTaskTool : IAiTool
{
    public const string ChangeName = "propose_create_task";

    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public CreateTaskTool(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string Name => ChangeName;

    public string Description =>
        "Propose creating a task, fully formed: assignee, sprint, board group, status, priority, estimate and dates "
        + "can all be set here rather than in a second change. Tags may be set here too.";

    public AiToolKind Kind => AiToolKind.Write;

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Tasks.Create };

    public IReadOnlySet<string> GetRequiredPermissions(JsonElement payload)
    {
        var tags = AiTagVocabulary.ReadRequested(payload);
        var hasTags = tags.Count > 0;

        if (!hasTags)
        {
            return RequiredPermissions;
        }

        return new HashSet<string>(RequiredPermissions, StringComparer.Ordinal) { NetptunePermissions.Tags.Assign };
    }

    public JsonDocument InputSchema { get; } = AiToolSchema.Object(
        """
        {
          "name": { "type": "string", "description": "The task name." },
          "projectId": { "type": "integer", "description": "The project the task belongs to." },
          "projectRef": { "type": "string", "description": "Handle of a project proposed earlier in this change set, instead of projectId." },
          "description": { "type": "string", "description": "Optional task description." },
          "statusId": { "type": "integer", "description": "Status id, from list_records. Defaults to the project's default status. A board group with a status of its own sets the task's status instead." },
          "assigneeId": { "type": "string", "description": "Workspace user id to assign, from list_records members." },
          "sprintId": { "type": "integer", "description": "Sprint to put the task in, from list_records. Must belong to the same project." },
          "sprintRef": { "type": "string", "description": "Handle of a sprint proposed earlier in this change set, instead of sprintId." },
          "boardGroupId": { "type": "integer", "description": "Board group to place the task in, from list_records." },
          "boardGroupRef": { "type": "string", "description": "Handle of a board group proposed earlier in this change set, instead of boardGroupId." },
          "tags": {
            "type": "array",
            "items": { "type": "string" },
            "description": "Tag names for the new task, from list_records or proposed with propose_tag_change."
          },
          "priority": {
            "type": "string",
            "enum": ["None", "Low", "Medium", "High", "Critical"],
            "description": "Priority to start the task at."
          },
          "estimateType": {
            "type": "string",
            "enum": ["StoryPoints", "Hours", "TShirt"],
            "description": "Unit the estimate is measured in. Required alongside estimateValue."
          },
          "estimateValue": { "type": "number", "description": "Estimate in the unit above. T-shirt sizes are 1 to 5, from XS to XL." },
          "startDate": { "type": "string", "description": "Optional start date as YYYY-MM-DD." },
          "dueDate": { "type": "string", "description": "Optional due date as YYYY-MM-DD." }
        }
        """,
        "name");

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var name = AiToolSchema.GetString(arguments, "name")?.Trim();
        var hasName = !string.IsNullOrWhiteSpace(name);

        if (!hasName)
        {
            return AiToolExecution.Failed("A task name is required.");
        }

        var parent = await AiParentLookup.Project(Mediator, ChangeSet, arguments, cancellationToken);

        if (parent.Error is not null)
        {
            return AiToolExecution.Failed(parent.Error);
        }

        var project = parent.Parent!;
        var description = AiToolSchema.GetString(arguments, "description");
        var refKey = ChangeSet.CreateRefKey();
        var fields = new List<AiChangeField>
        {
            new() { Name = "name", After = name },
            new() { Name = "project", After = project.Name },
        };

        AiToolSchema.AddOptionalField(fields, "description", description);

        var placement = await ReadPlacement(project, arguments, cancellationToken);

        if (placement.Error is not null)
        {
            return AiToolExecution.Failed(placement.Error);
        }

        fields.AddRange(placement.Fields);

        var tagError = await AddTagField(fields, arguments, cancellationToken);

        if (tagError is not null)
        {
            return AiToolExecution.Failed(tagError);
        }

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = Name,
            EntityType = "task",
            RefKey = refKey,
            Summary = Localized.Format(AppText.AiSummaryCreateTask, name, project.Name),
            Fields = fields,
            Payload = JsonDocument.Parse(arguments.GetRawText()),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed creating task \"{name}\" as {refKey}. "
            + "Nothing has been applied yet — the user must review and apply the change.");
    }

    private async Task<string?> AddTagField(
        List<AiChangeField> fields,
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var tags = AiTagVocabulary.ReadRequested(arguments);
        var hasTags = tags.Count > 0;

        if (!hasTags)
        {
            return null;
        }

        var unknownError = await AiTagVocabulary.FindUnknown(Mediator, ChangeSet, tags, null, cancellationToken);

        if (unknownError is not null)
        {
            return unknownError;
        }

        fields.Add(AiChangeFields.Values(
            "tags",
            AiChangeValueKind.Tag,
            [],
            tags.Select(AiChangeFields.Tag)));

        return null;
    }

    private sealed record TaskPlacement
    {
        public List<AiChangeField> Fields { get; init; } = [];

        public string? Error { get; init; }

        public static TaskPlacement Failed(string error)
        {
            return new TaskPlacement { Error = error };
        }
    }

    private async Task<TaskPlacement> ReadPlacement(
        AiParent project,
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var fields = new List<AiChangeField>();
        var statusId = AiToolSchema.GetInt(arguments, "statusId");

        if (statusId.HasValue)
        {
            var statuses = await Mediator.Send(new GetStatusesQuery(new StatusFilter()), cancellationToken);
            var status = statuses?.FirstOrDefault(item => item.Id == statusId.Value);

            if (status is null)
            {
                return TaskPlacement.Failed($"Status {statusId} is not in this workspace.");
            }

            fields.Add(AiChangeFields.Values(
                "status",
                AiChangeValueKind.Status,
                [],
                [AiChangeFields.Status(status.Id, status.Name, status.Color)]));
        }

        var assigneeId = AiToolSchema.GetString(arguments, "assigneeId");
        var hasAssignee = !string.IsNullOrWhiteSpace(assigneeId);

        if (hasAssignee)
        {
            var found = await Mediator.Send(new GetAssigneesByIdQuery([assigneeId!]), cancellationToken);
            var member = found.FirstOrDefault();

            if (member is null)
            {
                return TaskPlacement.Failed($"User {assigneeId} is not a member of this workspace.");
            }

            fields.Add(AiChangeFields.Values(
                "assignee",
                AiChangeValueKind.User,
                [],
                [AiChangeFields.User(member.Id, member.DisplayName, member.PictureUrl)]));
        }

        var sprintConflict = AiPendingReference.Conflict(arguments, "sprintId", "sprintRef");

        if (sprintConflict is not null)
        {
            return TaskPlacement.Failed(sprintConflict);
        }

        var sprintRef = AiPendingReference.Read(arguments, "sprintRef");

        if (sprintRef is not null)
        {
            var pendingSprint = AiPendingReference.Find(ChangeSet, sprintRef, "sprint");

            if (pendingSprint is null)
            {
                return TaskPlacement.Failed(AiPendingReference.Missing(sprintRef, "sprint"));
            }

            fields.Add(AiChangeFields.Values(
                "sprint",
                AiChangeValueKind.Sprint,
                [],
                [AiChangeFields.Sprint(null, pendingSprint.Summary)]));
        }

        var sprintId = AiToolSchema.GetInt(arguments, "sprintId");

        if (sprintId.HasValue)
        {
            // An existing sprint belongs to an existing project, so it can never belong to one
            // this change set has not created yet.
            if (project.IsPending)
            {
                return TaskPlacement.Failed(
                    "A task in a project proposed in this change set cannot join an existing sprint. "
                    + "Propose the sprint with propose_sprint_change (action create) "
                    + "and pass its handle as sprintRef.");
            }

            var sprint = await AiSprintLookup.Find(Mediator, sprintId.Value, cancellationToken);

            if (sprint is null)
            {
                return TaskPlacement.Failed($"Sprint {sprintId} is not in this workspace.");
            }

            var belongsToProject = sprint.ProjectId == project.Id;

            if (!belongsToProject)
            {
                return TaskPlacement.Failed($"Sprint “{sprint.Name}” belongs to a different project.");
            }

            fields.Add(AiChangeFields.Values(
                "sprint",
                AiChangeValueKind.Sprint,
                [],
                [AiChangeFields.Sprint(sprint.Id, sprint.Name)]));
        }

        var boardGroupError = await AddBoardGroupField(fields, project, arguments, cancellationToken);

        if (boardGroupError is not null)
        {
            return TaskPlacement.Failed(boardGroupError);
        }

        var scheduleError = AddScheduleFields(fields, arguments);

        if (scheduleError is not null)
        {
            return TaskPlacement.Failed(scheduleError);
        }

        return new TaskPlacement { Fields = fields };
    }

    private async Task<string?> AddBoardGroupField(
        List<AiChangeField> fields,
        AiParent project,
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var boardGroupId = AiToolSchema.GetInt(arguments, "boardGroupId");
        var boardGroupRef = AiPendingReference.Read(arguments, "boardGroupRef");

        if (boardGroupRef is not null)
        {
            if (boardGroupId.HasValue)
            {
                return "Pass boardGroupId or boardGroupRef, not both.";
            }

            var pending = await AiPendingBoardGroupLookup.Find(Mediator, ChangeSet, boardGroupRef, cancellationToken);

            if (pending.Error is not null)
            {
                return pending.Error;
            }

            var group = pending.Group!;
            var projectRef = AiPendingReference.Read(arguments, "projectRef");
            var mismatch = AiPendingBoardGroupLookup.FindProjectMismatch(group, project.Id, projectRef);

            if (mismatch is not null)
            {
                return mismatch;
            }

            fields.Add(AiChangeFields.BoardGroup(null, group.Label));

            return null;
        }

        if (!boardGroupId.HasValue)
        {
            return null;
        }

        if (project.IsPending)
        {
            return "A task in a project proposed in this change set cannot join an existing board group. "
                + "Pass the boardGroupRef of a group proposed on one of its boards, "
                + "or leave both unset and it lands in the new project's default board.";
        }

        var existing = await AiBoardLookup.FindGroup(Mediator, boardGroupId.Value, cancellationToken);

        if (existing is null)
        {
            return $"Board group {boardGroupId} is not in this workspace.";
        }

        var projectMismatch = AiBoardLookup.FindProjectMismatch(existing, project.Id);

        if (projectMismatch is not null)
        {
            return projectMismatch;
        }

        fields.Add(AiChangeFields.BoardGroup(existing.Id, $"{existing.BoardName} · {existing.Name}"));

        var groupStatus = await AiBoardLookup.FindGroupStatus(Mediator, existing.Id, null, cancellationToken);

        if (groupStatus is null)
        {
            return null;
        }

        var requestedStatusId = AiToolSchema.GetInt(arguments, "statusId");

        if (requestedStatusId.HasValue)
        {
            return requestedStatusId == groupStatus.Id ? null : AiBoardLookup.StatusConflict(existing, groupStatus);
        }

        fields.Add(AiChangeFields.Values(
            "status",
            AiChangeValueKind.Status,
            [],
            [AiChangeFields.Status(groupStatus.Id, groupStatus.Name, groupStatus.Color)]));

        return null;
    }

    private static string? AddScheduleFields(List<AiChangeField> fields, JsonElement arguments)
    {
        var priority = AiToolSchema.GetString(arguments, "priority");
        var hasPriority = !string.IsNullOrWhiteSpace(priority);
        var isPriorityKnown = !hasPriority || AiToolSchema.TryParseEnum<TaskPriority>(priority, out _);

        if (!isPriorityKnown)
        {
            return $"“{priority}” is not a priority. Use None, Low, Medium, High or Critical.";
        }

        AiToolSchema.AddOptionalField(fields, "priority", priority);

        var estimateType = AiToolSchema.GetString(arguments, "estimateType");
        var estimateValue = AiToolSchema.GetDecimal(arguments, "estimateValue");
        var hasEstimateType = !string.IsNullOrWhiteSpace(estimateType);
        var isEstimateKnown = !hasEstimateType || AiToolSchema.TryParseEnum<EstimateType>(estimateType, out _);

        if (!isEstimateKnown)
        {
            return $"“{estimateType}” is not an estimate unit. Use StoryPoints, Hours or TShirt.";
        }

        var isEstimatePaired = hasEstimateType == estimateValue.HasValue;

        if (!isEstimatePaired)
        {
            return "An estimate needs both estimateType and estimateValue.";
        }

        var isTShirt = hasEstimateType
            && AiToolSchema.TryParseEnum<EstimateType>(estimateType, out var unit)
            && unit == EstimateType.TShirt;
        var isOutOfTShirtRange = isTShirt && !ProjectTaskEstimate.IsTShirtSize(estimateValue!.Value);

        if (isOutOfTShirtRange)
        {
            return "T-shirt estimates run from 1 (XS) to 5 (XL).";
        }

        if (estimateValue.HasValue)
        {
            fields.Add(new AiChangeField { Name = "estimate", After = $"{estimateValue.Value:0.##} {estimateType}" });
        }

        return AddDateFields(fields, arguments);
    }

    private static string? AddDateFields(List<AiChangeField> fields, JsonElement arguments)
    {
        var startMessage = AddDateField(fields, arguments, "startDate", out var startDate);

        if (startMessage is not null)
        {
            return startMessage;
        }

        var dueMessage = AddDateField(fields, arguments, "dueDate", out var dueDate);

        if (dueMessage is not null)
        {
            return dueMessage;
        }

        var isScheduleValid = ProjectTaskSchedule.IsValid(startDate, dueDate);

        if (!isScheduleValid)
        {
            return $"The start date {startDate:yyyy-MM-dd} falls after the due date {dueDate:yyyy-MM-dd}; "
                + "a task must start on or before it is due.";
        }

        return null;
    }

    private static string? AddDateField(
        List<AiChangeField> fields,
        JsonElement arguments,
        string name,
        out DateOnly? date)
    {
        date = null;

        var raw = AiToolSchema.GetString(arguments, name);
        var hasValue = !string.IsNullOrWhiteSpace(raw);

        if (!hasValue)
        {
            return null;
        }

        var isParsed = DateOnly.TryParse(raw, out var parsed);

        if (!isParsed)
        {
            return $"“{name}” must be a date in YYYY-MM-DD form.";
        }

        date = parsed;
        fields.Add(AiChangeFields.Date(name, null, parsed));

        return null;
    }
}
