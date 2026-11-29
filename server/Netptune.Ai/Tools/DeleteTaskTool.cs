using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Services.Ai;
using Netptune.Handlers.Tasks.Queries;

namespace Netptune.Ai.Tools;

public sealed class DeleteTaskTool : IAiTool
{
    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public DeleteTaskTool(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string Name => "propose_delete_task";

    public string Description =>
        "Propose deleting a task — for duplicates, mistakes and abandoned work. "
        + "The task is archived rather than erased, so it can be restored afterwards. "
        + "It leaves boards, task lists and search but stays in its sprint and that sprint's reports. "
        + "Only tasks go through this tool; boards and projects have their own change tools.";

    public AiToolKind Kind => AiToolKind.Write;

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Tasks.Delete };

    public JsonDocument InputSchema { get; } = AiToolSchema.Object(
        """
        {
          "taskId": { "type": "integer", "description": "The id of the task to delete." },
          "reason": { "type": "string", "description": "Why the task should go, shown to the user in the review." }
        }
        """,
        "taskId");

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var taskId = AiToolSchema.GetInt(arguments, "taskId");

        if (!taskId.HasValue)
        {
            return AiToolExecution.Failed("A taskId is required.");
        }

        var task = await Mediator.Send(new GetTaskQuery(taskId.Value), cancellationToken);

        if (task is null)
        {
            return AiToolExecution.Failed($"Task {taskId} was not found in this workspace.");
        }

        var fields = new List<AiChangeField>
        {
            AiChangeFields.Values(
                "task",
                AiChangeValueKind.Task,
                [AiChangeFields.Task(task.Id, task.SystemId, task.Name)],
                []),
            AiChangeFields.Values(
                "status",
                AiChangeValueKind.Status,
                [AiChangeFields.Status(task.StatusId, task.StatusName, task.StatusColor)],
                []),
        };

        AiToolSchema.AddOptionalField(fields, "reason", AiToolSchema.GetString(arguments, "reason"));

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = Name,
            EntityType = "task",
            EntityId = task.Id,
            Summary = Localized.Format(AppText.AiSummaryDeleteTask, task.Name, task.SystemId),
            Fields = fields,
            Payload = JsonSerializer.SerializeToDocument(new { taskId = task.Id }),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed deleting {task.SystemId}. Nothing has been deleted yet — the user must review and apply the change.");
    }
}
