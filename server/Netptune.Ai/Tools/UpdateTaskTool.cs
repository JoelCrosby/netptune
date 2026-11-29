using System.Text.Json;
using System.Text.Json.Nodes;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Ai.Execution.ChangeHandlers;

using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Models.ProjectTasks;
using Netptune.Core.Requests;
using Netptune.Core.Services.Ai;
using Netptune.Core.ViewModels.ProjectTasks;
using Netptune.Handlers.BoardGroups.Queries;
using Netptune.Handlers.Statuses.Queries;
using Netptune.Handlers.Tasks.Queries;
using Netptune.Handlers.Users.Queries;

namespace Netptune.Ai.Tools;

public sealed class UpdateTaskTool : IAiTool
{
    public const string UpdateChange = "propose_update_task";

    private const int MaximumBatchSize = 50;

    private static readonly string[] ClearableFields = ["startDate", "dueDate"];

    private static readonly string[] TextFields = ["name", "description"];

    private static readonly string[] FieldArguments =
    [
        "name",
        "description",
        "statusId",
        "priority",
        "startDate",
        "dueDate",
        "estimateType",
        "estimateValue",
        "clear",
    ];

    private static readonly Dictionary<string, string> PermissionsByChange = new(StringComparer.Ordinal)
    {
        [UpdateChange] = NetptunePermissions.Tasks.Update,
        [AiTaskChangeDrafts.AssignChange] = NetptunePermissions.Tasks.Reassign,
        [AiTaskChangeDrafts.TagsChange] = NetptunePermissions.Tags.Assign,
        [AiTaskChangeDrafts.BoardGroupChange] = NetptunePermissions.Tasks.Move,
        [AiTaskChangeDrafts.BoardRemovalChange] = NetptunePermissions.Tasks.Move,
    };

    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public UpdateTaskTool(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string Name => UpdateChange;

    public string Description =>
        "Propose changing an existing task: name, description, status, priority, dates, estimate, "
        + "assignees, tags, board group or the boards it is on. Send only what should change. "
        + "A task proposed earlier in this change set can take tags here by taskRef; set the rest when proposing it. "
        + "To change many tasks in one call, send updates instead: an array of up to 50 objects, each taking the same "
        + "fields as a single update. Each task is proposed or refused on its own, and the result says which.";

    public AiToolKind Kind => AiToolKind.Write;

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Tasks.Read };

    public IReadOnlyList<string> ProposedChanges { get; } = [.. PermissionsByChange.Keys];

    public JsonDocument InputSchema { get; } = AiToolSchema.Object(
        """
        {
          "taskId": { "type": "integer", "description": "The id of the task to change." },
          "taskRef": { "type": "string", "description": "Handle of a task proposed earlier in this change set, to tag it." },
          "name": { "type": "string", "description": "New task name." },
          "description": { "type": "string", "description": "New task description." },
          "statusId": { "type": "integer", "description": "New status id, from list_records. Changing the status also moves the task's cards into the column mapped to that status on each board that has one." },
          "priority": {
            "type": "string",
            "enum": ["None", "Low", "Medium", "High", "Critical"],
            "description": "New priority. Use None to take a priority off the task."
          },
          "startDate": { "type": "string", "description": "New start date as YYYY-MM-DD." },
          "dueDate": { "type": "string", "description": "New due date as YYYY-MM-DD." },
          "estimateType": {
            "type": "string",
            "enum": ["StoryPoints", "Hours", "TShirt"],
            "description": "Unit the estimate is measured in. Required when the task has no estimate yet."
          },
          "estimateValue": {
            "type": "number",
            "description": "Estimate in the unit above. T-shirt sizes are 1 to 5, from XS to XL."
          },
          "clear": {
            "type": "array",
            "items": { "type": "string", "enum": ["startDate", "dueDate"] },
            "description": "Dates to remove from the task. A date cannot be both cleared and set."
          },
          "assigneeIds": {
            "type": "array",
            "items": { "type": "string" },
            "description": "The complete set of assignee ids, from list_records members. An empty array clears them."
          },
          "tags": {
            "type": "array",
            "items": { "type": "string" },
            "description": "The complete set of tag names, existing or proposed with propose_tag_change. An empty array clears them."
          },
          "boardGroupId": { "type": "integer", "description": "Board group (the column on a board) to move the task into. A group with a status of its own sets the task's status too, which moves the task's cards on its other boards into their column for that status where one exists. A group on a board the task is not on yet adds it to that board and leaves it on its other boards; name those in removeFromBoardIds to move it off them." },
          "boardGroupRef": { "type": "string", "description": "Handle of a board group proposed earlier in this change set, instead of boardGroupId." },
          "removeFromBoardIds": {
            "type": "array",
            "items": { "type": "integer" },
            "description": "Boards to take the task off, from the boardId of its placements in get_task. Send with boardGroupId to move a task to another board rather than add it there."
          },
          "updates": {
            "type": "array",
            "items": { "type": "object" },
            "description": "Several updates at once, each an object with taskId or taskRef and the fields above. Use instead of the top-level fields."
          }
        }
        """);

    public bool IsAvailable(IReadOnlySet<string> permissions)
    {
        var canRead = RequiredPermissions.All(permissions.Contains);
        var canChangeSomething = PermissionsByChange.Values.Any(permissions.Contains);

        return canRead && canChangeSomething;
    }

    public IReadOnlySet<string> GetRequiredPermissions(JsonElement arguments)
    {
        var updates = ReadUpdates(arguments);

        if (updates is null)
        {
            return GetUpdatePermissions(arguments);
        }

        var required = new HashSet<string>(StringComparer.Ordinal);

        foreach (var update in updates)
        {
            required.UnionWith(GetUpdatePermissions(update));
        }

        return required;
    }

    private static IReadOnlySet<string> GetUpdatePermissions(JsonElement arguments)
    {
        var required = new HashSet<string>(StringComparer.Ordinal);
        var changesFields = FieldArguments.Any(name => HasArgument(arguments, name));
        var changesAssignees = HasArgument(arguments, "assigneeIds");
        var changesTags = HasArgument(arguments, "tags");
        var changesBoardGroup = ChangesBoardGroup(arguments);

        if (changesFields)
        {
            required.Add(PermissionsByChange[UpdateChange]);
        }

        if (changesAssignees)
        {
            required.Add(PermissionsByChange[AiTaskChangeDrafts.AssignChange]);
        }

        if (changesTags)
        {
            required.Add(PermissionsByChange[AiTaskChangeDrafts.TagsChange]);
        }

        if (changesBoardGroup)
        {
            required.Add(PermissionsByChange[AiTaskChangeDrafts.BoardGroupChange]);
        }

        return required;
    }

    public IReadOnlySet<string> GetChangePermissions(string changeName, JsonElement payload)
    {
        var isKnownChange = PermissionsByChange.TryGetValue(changeName, out var permission);
        var resolved = isKnownChange ? permission! : NetptunePermissions.Tasks.Update;

        return new HashSet<string>(StringComparer.Ordinal) { resolved };
    }

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var updates = ReadUpdates(arguments);

        if (updates is null)
        {
            return await ExecuteUpdate(arguments, new AiTaskLookups(), cancellationToken);
        }

        var targetsTopLevelTask = HasArgument(arguments, "taskId") || HasArgument(arguments, "taskRef");

        if (targetsTopLevelTask)
        {
            return AiToolExecution.Failed("Send either one task's fields or updates, not both.");
        }

        return await ExecuteBatch(updates, cancellationToken);
    }

    private static List<JsonElement>? ReadUpdates(JsonElement arguments)
    {
        var isObject = arguments.ValueKind == JsonValueKind.Object;

        if (!isObject || !arguments.TryGetProperty("updates", out var updates))
        {
            return null;
        }

        var isArray = updates.ValueKind == JsonValueKind.Array;

        return isArray ? [.. updates.EnumerateArray()] : null;
    }

    private async Task<AiToolExecution> ExecuteBatch(List<JsonElement> updates, CancellationToken cancellationToken)
    {
        if (updates.Count == 0)
        {
            return AiToolExecution.Failed("updates is empty. Send at least one update.");
        }

        if (updates.Count > MaximumBatchSize)
        {
            return AiToolExecution.Failed($"Send at most {MaximumBatchSize} updates at a time.");
        }

        var nonObject = updates.Any(update => update.ValueKind != JsonValueKind.Object);

        if (nonObject)
        {
            return AiToolExecution.Failed("Every entry in updates must be an object with taskId or taskRef.");
        }

        var targets = updates.Select(DescribeTarget).ToList();
        var duplicates = targets
            .OfType<string>()
            .GroupBy(target => target, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();

        if (duplicates.Count > 0)
        {
            return AiToolExecution.Failed(
                $"Each task can appear in updates only once; combine the changes for {string.Join(", ", duplicates)}.");
        }

        var lookups = await PreloadLookups(updates, cancellationToken);
        var proposed = new List<string>();
        var refused = new List<object>();

        for (var index = 0; index < updates.Count; index++)
        {
            var execution = await ExecuteUpdate(updates[index], lookups, cancellationToken);
            var target = targets[index] ?? $"updates[{index}]";

            if (execution.IsError)
            {
                refused.Add(new { task = target, reason = execution.Content });

                continue;
            }

            proposed.Add(target);
        }

        var summary = new
        {
            proposed,
            refused,
            note = "Nothing has been applied yet — the user must review and apply the proposed changes.",
        };

        var content = JsonSerializer.Serialize(summary);

        if (proposed.Count == 0)
        {
            return AiToolExecution.Failed(content);
        }

        return AiToolExecution.Success(content);
    }

    private static string? DescribeTarget(JsonElement update)
    {
        var taskRef = AiPendingReference.Read(update, "taskRef");
        var taskId = AiToolSchema.GetInt(update, "taskId");

        return taskRef ?? taskId?.ToString();
    }

    private async Task<AiTaskLookups> PreloadLookups(List<JsonElement> updates, CancellationToken cancellationToken)
    {
        var taskIds = updates
            .Select(update => AiToolSchema.GetInt(update, "taskId"))
            .OfType<int>()
            .Distinct()
            .ToList();

        var tasks = await Mediator.Send(new GetTasksByIdQuery(taskIds), cancellationToken);
        var assigneeIds = updates
            .SelectMany(update => AiToolSchema.GetStringArray(update, "assigneeIds"))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var tagNames = updates
            .SelectMany(AiTagVocabulary.ReadRequested)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var movesBoardGroups = updates.Any(update => HasArgument(update, "boardGroupId"));

        var members = assigneeIds.Count == 0
            ? []
            : await Mediator.Send(new GetAssigneesByIdQuery(assigneeIds), cancellationToken);
        var existingTagNames = tagNames.Count == 0
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : await AiTagVocabulary.ReadExistingNames(Mediator, tagNames, cancellationToken);
        var boardGroups = movesBoardGroups
            ? await Mediator.Send(new GetBoardGroupOptionsQuery(), cancellationToken)
            : null;

        return new AiTaskLookups
        {
            Tasks = tasks.ToDictionary(task => task.Id),
            Members = members.ToDictionary(member => member.Id, StringComparer.Ordinal),
            ExistingTagNames = existingTagNames.ToHashSet(StringComparer.OrdinalIgnoreCase),
            BoardGroups = boardGroups,
        };
    }

    private async Task<AiToolExecution> ExecuteUpdate(
        JsonElement arguments,
        AiTaskLookups lookups,
        CancellationToken cancellationToken)
    {
        var target = await ResolveTarget(arguments, lookups, cancellationToken);

        if (target.Error is not null)
        {
            return AiToolExecution.Failed(target.Error);
        }

        var resolved = target.Target!;
        var task = resolved.Task;
        var drafts = new List<AiChangeDraft>();

        if (task is not null)
        {
            var fieldResult = await ProposeFields(task, arguments, lookups, cancellationToken);
            var changesAssignees = HasArgument(arguments, "assigneeIds");
            var assigneeResult = changesAssignees
                ? await AiTaskChangeDrafts.Assignees(Mediator, task, arguments, lookups, cancellationToken)
                : AiTaskDraftResult.Unchanged;

            var boardGroupResult = await ProposeBoardGroup(task, arguments, lookups, cancellationToken);
            var removalResult = ProposeBoardRemovals(task, arguments, boardGroupResult.Draft);

            var taskError = fieldResult.Error ?? assigneeResult.Error ?? boardGroupResult.Error ?? removalResult.Error;

            if (taskError is not null)
            {
                return AiToolExecution.Failed(taskError);
            }

            AddDraft(drafts, fieldResult);
            AddDraft(drafts, assigneeResult);
            AddDraft(drafts, boardGroupResult);
            drafts.AddRange(removalResult.Drafts);
        }

        var changesTags = HasArgument(arguments, "tags");

        if (changesTags)
        {
            var tagResult = await AiTaskChangeDrafts.Tags(
                Mediator,
                ChangeSet,
                resolved,
                arguments,
                lookups,
                cancellationToken);

            if (tagResult.Error is not null)
            {
                return AiToolExecution.Failed(tagResult.Error);
            }

            AddDraft(drafts, tagResult);
        }

        if (drafts.Count == 0)
        {
            return AiToolExecution.Failed("No changes were supplied for this task.");
        }

        foreach (var draft in drafts)
        {
            ChangeSet.Add(draft);
        }

        return AiToolExecution.Success(
            $"Proposed updating “{resolved.Name}”. "
            + "Nothing has been applied yet — the user must review and apply the change.");
    }

    private sealed record TargetResult(AiTaskTarget? Target, string? Error);

    private async Task<TargetResult> ResolveTarget(
        JsonElement arguments,
        AiTaskLookups lookups,
        CancellationToken cancellationToken)
    {
        var taskRef = AiPendingReference.Read(arguments, "taskRef");

        if (taskRef is not null)
        {
            return ResolvePendingTarget(arguments, taskRef);
        }

        var taskId = AiToolSchema.GetInt(arguments, "taskId");

        if (!taskId.HasValue)
        {
            return new TargetResult(null, "A taskId is required, or a taskRef for a task proposed in this change set.");
        }

        var task = lookups.Tasks is null
            ? await Mediator.Send(new GetTaskQuery(taskId.Value), cancellationToken)
            : lookups.Tasks.GetValueOrDefault(taskId.Value);

        if (task is null)
        {
            return new TargetResult(null, $"Task {taskId} was not found in this workspace.");
        }

        return new TargetResult(new AiTaskTarget { Task = task, Name = task.Name }, null);
    }

    private TargetResult ResolvePendingTarget(JsonElement arguments, string taskRef)
    {
        var pending = AiPendingReference.Find(ChangeSet, taskRef, "task");

        if (pending is null)
        {
            return new TargetResult(null, AiPendingReference.Missing(taskRef, "task"));
        }

        var changesFields = FieldArguments.Any(name => HasArgument(arguments, name));
        var changesAssignees = HasArgument(arguments, "assigneeIds");
        var changesBoardGroup = ChangesBoardGroup(arguments);
        var changesMoreThanTags = changesFields || changesAssignees || changesBoardGroup;

        if (changesMoreThanTags)
        {
            return new TargetResult(
                null,
                "A task proposed in this change set only takes tags here. Set everything else on propose_create_task.");
        }

        var target = new AiTaskTarget { RefKey = taskRef, Name = AiPendingReference.ProposedName(pending) };

        return new TargetResult(target, null);
    }

    private async Task<AiTaskDraftResult> ProposeFields(
        TaskViewModel task,
        JsonElement arguments,
        AiTaskLookups lookups,
        CancellationToken cancellationToken)
    {
        var cleared = ReadCleared(arguments);
        var unknownClear = cleared.FirstOrDefault(field => !ClearableFields.Contains(field));

        if (unknownClear is not null)
        {
            return AiTaskDraftResult.Failed($"“{unknownClear}” cannot be cleared. Only startDate and dueDate can.");
        }

        var fields = new List<AiChangeField>();
        var proposedDescription = AiToolSchema.GetString(arguments, "description");

        AddChangedField(fields, "name", task.Name, AiToolSchema.GetString(arguments, "name"));
        AddChangedField(fields, "description", task.Description, proposedDescription);

        var dateMessage = AddDateFields(fields, task, arguments, cleared);

        if (dateMessage is not null)
        {
            return AiTaskDraftResult.Failed(dateMessage);
        }

        var priorityMessage = AddPriorityField(fields, task, arguments);

        if (priorityMessage is not null)
        {
            return AiTaskDraftResult.Failed(priorityMessage);
        }

        var estimateMessage = AddEstimateField(fields, task, arguments);

        if (estimateMessage is not null)
        {
            return AiTaskDraftResult.Failed(estimateMessage);
        }

        var statusMessage = await AddStatusField(fields, task, arguments, lookups, cancellationToken);

        if (statusMessage is not null)
        {
            return AiTaskDraftResult.Failed(statusMessage);
        }

        if (fields.Count == 0)
        {
            return AiTaskDraftResult.Unchanged;
        }

        var changedNames = AiFieldNames.Describe(fields);

        return AiTaskDraftResult.Proposed(new AiChangeDraft
        {
            ToolName = UpdateChange,
            EntityType = "task",
            EntityId = task.Id,
            Summary = Localized.Format(AppText.AiSummaryUpdateNamed, changedNames, task.Name),
            Fields = fields,
            Payload = CreateFieldPayload(task, arguments, fields),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });
    }

    private async Task<AiTaskDraftResult> ProposeBoardGroup(
        TaskViewModel task,
        JsonElement arguments,
        AiTaskLookups lookups,
        CancellationToken cancellationToken)
    {
        var boardGroupId = AiToolSchema.GetInt(arguments, "boardGroupId");
        var boardGroupRef = AiPendingReference.Read(arguments, "boardGroupRef");

        if (boardGroupRef is null)
        {
            return boardGroupId.HasValue
                ? await AiTaskChangeDrafts.BoardGroup(
                    Mediator,
                    task,
                    boardGroupId.Value,
                    AiToolSchema.GetInt(arguments, "statusId"),
                    lookups,
                    cancellationToken)
                : AiTaskDraftResult.Unchanged;
        }

        if (boardGroupId.HasValue)
        {
            return AiTaskDraftResult.Failed("Pass boardGroupId or boardGroupRef, not both.");
        }

        var pending = await AiPendingBoardGroupLookup.Find(Mediator, ChangeSet, boardGroupRef, cancellationToken);

        if (pending.Error is not null)
        {
            return AiTaskDraftResult.Failed(pending.Error);
        }

        return AiTaskChangeDrafts.PendingBoardGroup(task, pending.Group!);
    }

    private sealed record BoardRemovalResult(List<AiChangeDraft> Drafts, string? Error);

    private static BoardRemovalResult ProposeBoardRemovals(
        TaskViewModel task,
        JsonElement arguments,
        AiChangeDraft? move)
    {
        var boardIds = AiToolSchema.GetIntArray(arguments, "removeFromBoardIds").Distinct().ToList();

        if (boardIds.Count == 0)
        {
            return new BoardRemovalResult([], null);
        }

        var missingBoardIds = boardIds
            .Where(boardId => task.Placements.All(placement => placement.BoardId != boardId))
            .ToList();

        if (missingBoardIds.Count > 0)
        {
            return new BoardRemovalResult(
                [],
                $"“{task.Name}” is not on these boards: {string.Join(", ", missingBoardIds)}. "
                + "Use the boardId of its placements from get_task.");
        }

        var targetBoardId = move is null ? null : AiChangePayload.ReadInt(move.Payload.RootElement, "boardId");
        var targetPlacement = task.Placements.FirstOrDefault(placement => placement.BoardId == targetBoardId);
        var removesTargetBoard = targetPlacement is not null && boardIds.Contains(targetPlacement.BoardId);

        if (removesTargetBoard)
        {
            return new BoardRemovalResult(
                [],
                $"The task is moving onto “{targetPlacement!.BoardName}”, "
                + "so that board cannot also be in removeFromBoardIds.");
        }

        var drafts = task.Placements
            .Where(placement => boardIds.Contains(placement.BoardId))
            .Select(placement => AiTaskChangeDrafts.BoardRemoval(task, placement))
            .ToList();

        return new BoardRemovalResult(drafts, null);
    }

    private static bool ChangesBoardGroup(JsonElement arguments)
    {
        return HasArgument(arguments, "boardGroupId")
            || HasArgument(arguments, "boardGroupRef")
            || HasArgument(arguments, "removeFromBoardIds");
    }

    // A blank name or description is left out of the review, so it must stay out of what gets applied too.
    private static JsonDocument CreateFieldPayload(
        TaskViewModel task,
        JsonElement arguments,
        List<AiChangeField> fields)
    {
        var payload = new JsonObject { ["taskId"] = task.Id };
        var shown = fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
        var fieldArguments = arguments
            .EnumerateObject()
            .Where(property => FieldArguments.Contains(property.Name))
            .Where(property => !TextFields.Contains(property.Name) || shown.Contains(property.Name));

        foreach (var property in fieldArguments)
        {
            payload[property.Name] = JsonNode.Parse(property.Value.GetRawText());
        }

        return JsonDocument.Parse(payload.ToJsonString());
    }

    private static void AddDraft(List<AiChangeDraft> drafts, AiTaskDraftResult result)
    {
        if (result.Draft is not null)
        {
            drafts.Add(result.Draft);
        }
    }

    private static bool HasArgument(JsonElement arguments, string name)
    {
        var isObject = arguments.ValueKind == JsonValueKind.Object;

        return isObject && arguments.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;
    }

    private static List<string> ReadCleared(JsonElement arguments)
    {
        var isObject = arguments.ValueKind == JsonValueKind.Object;

        if (!isObject)
        {
            return [];
        }

        var hasProperty = arguments.TryGetProperty("clear", out var value) && value.ValueKind == JsonValueKind.Array;

        if (!hasProperty)
        {
            return [];
        }

        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()!)
            .ToList();
    }

    private static string? AddDateFields(
        List<AiChangeField> fields,
        TaskViewModel task,
        JsonElement arguments,
        List<string> cleared)
    {
        var startMessage = AddDateField(fields, "startDate", task.StartDate, arguments, cleared);

        if (startMessage is not null)
        {
            return startMessage;
        }

        var dueMessage = AddDateField(fields, "dueDate", task.DueDate, arguments, cleared);

        if (dueMessage is not null)
        {
            return dueMessage;
        }

        var startDate = ResolveDate("startDate", task.StartDate, arguments, cleared);
        var dueDate = ResolveDate("dueDate", task.DueDate, arguments, cleared);
        var isScheduleValid = ProjectTaskSchedule.IsValid(startDate, dueDate);

        if (!isScheduleValid)
        {
            return $"This would leave the task starting {startDate:yyyy-MM-dd} but due {dueDate:yyyy-MM-dd}; "
                + "a task must start on or before it is due.";
        }

        return null;
    }

    private static DateOnly? ResolveDate(string name, DateOnly? before, JsonElement arguments, List<string> cleared)
    {
        var isCleared = cleared.Contains(name);

        if (isCleared)
        {
            return null;
        }

        var raw = AiToolSchema.GetString(arguments, name);
        var hasValue = !string.IsNullOrWhiteSpace(raw);

        return hasValue ? DateOnly.Parse(raw!) : before;
    }

    private static string? AddDateField(
        List<AiChangeField> fields,
        string name,
        DateOnly? before,
        JsonElement arguments,
        List<string> cleared)
    {
        var raw = AiToolSchema.GetString(arguments, name);
        var isCleared = cleared.Contains(name);
        var hasValue = !string.IsNullOrWhiteSpace(raw);

        if (isCleared && hasValue)
        {
            return $"“{name}” cannot be set and cleared in the same change.";
        }

        if (isCleared)
        {
            var wasSet = before.HasValue;

            if (wasSet)
            {
                fields.Add(AiChangeFields.Date(name, before, null));
            }

            return null;
        }

        if (!hasValue)
        {
            return null;
        }

        var isParsed = DateOnly.TryParse(raw, out var parsed);

        if (!isParsed)
        {
            return $"“{name}” must be a date in YYYY-MM-DD form.";
        }

        var isUnchanged = before == parsed;

        if (!isUnchanged)
        {
            fields.Add(AiChangeFields.Date(name, before, parsed));
        }

        return null;
    }

    private static string? AddPriorityField(List<AiChangeField> fields, TaskViewModel task, JsonElement arguments)
    {
        var raw = AiToolSchema.GetString(arguments, "priority");
        var hasValue = !string.IsNullOrWhiteSpace(raw);

        if (!hasValue)
        {
            return null;
        }

        var isParsed = AiToolSchema.TryParseEnum<TaskPriority>(raw, out var priority);

        if (!isParsed)
        {
            return $"“{raw}” is not a priority. Use None, Low, Medium, High or Critical.";
        }

        var before = task.Priority ?? TaskPriority.None;

        AddChangedField(fields, "priority", before.ToString(), priority.ToString());

        return null;
    }

    private static string? AddEstimateField(List<AiChangeField> fields, TaskViewModel task, JsonElement arguments)
    {
        var rawType = AiToolSchema.GetString(arguments, "estimateType");
        var value = AiToolSchema.GetDecimal(arguments, "estimateValue");
        var hasType = !string.IsNullOrWhiteSpace(rawType);

        if (!hasType && !value.HasValue)
        {
            return null;
        }

        var isParsed = !hasType || AiToolSchema.TryParseEnum<EstimateType>(rawType, out _);

        if (!isParsed)
        {
            return $"“{rawType}” is not an estimate unit. Use StoryPoints, Hours or TShirt.";
        }

        var type = hasType ? Enum.Parse<EstimateType>(rawType!, true) : task.EstimateType;

        if (!type.HasValue)
        {
            return "This task has no estimate unit yet, so estimateType is required alongside estimateValue.";
        }

        var resolved = value ?? task.EstimateValue;

        if (!resolved.HasValue)
        {
            return "An estimateValue is required to give this task an estimate.";
        }

        var isTShirt = type.Value == EstimateType.TShirt;
        var isTShirtSize = ProjectTaskEstimate.IsTShirtSize(resolved.Value);

        var isOutOfTShirtRange = isTShirt && !isTShirtSize;

        if (isOutOfTShirtRange)
        {
            return "T-shirt estimates run from 1 (XS) to 5 (XL).";
        }

        var before = FormatEstimate(task.EstimateType, task.EstimateValue);

        AddChangedField(fields, "estimate", before, FormatEstimate(type, resolved));

        return null;
    }

    private static string? FormatEstimate(EstimateType? type, decimal? value)
    {
        var hasEstimate = type.HasValue && value.HasValue;

        if (!hasEstimate)
        {
            return null;
        }

        return $"{value!.Value:0.##} {type!.Value}";
    }

    private async Task<string?> AddStatusField(
        List<AiChangeField> fields,
        TaskViewModel task,
        JsonElement arguments,
        AiTaskLookups lookups,
        CancellationToken cancellationToken)
    {
        var statusId = AiToolSchema.GetInt(arguments, "statusId");

        if (!statusId.HasValue)
        {
            return null;
        }

        lookups.Statuses ??= await Mediator.Send(new GetStatusesQuery(new StatusFilter()), cancellationToken) ?? [];

        var status = lookups.Statuses.FirstOrDefault(item => item.Id == statusId.Value);

        if (status is null)
        {
            return $"Status {statusId} is not in this workspace.";
        }

        var isUnchanged = task.StatusId == status.Id;

        if (isUnchanged)
        {
            return null;
        }

        fields.Add(AiChangeFields.Values(
            "status",
            AiChangeValueKind.Status,
            [AiChangeFields.Status(task.StatusId, task.StatusName, task.StatusColor)],
            [AiChangeFields.Status(status.Id, status.Name, status.Color)]));

        return null;
    }

    private static void AddChangedField(
        List<AiChangeField> fields,
        string name,
        string? before,
        string? after)
    {
        var hasValue = !string.IsNullOrWhiteSpace(after);

        if (!hasValue)
        {
            return;
        }

        var isUnchanged = string.Equals(before, after, StringComparison.Ordinal);

        if (isUnchanged)
        {
            return;
        }

        fields.Add(new AiChangeField { Name = name, Before = before, After = after });
    }
}
