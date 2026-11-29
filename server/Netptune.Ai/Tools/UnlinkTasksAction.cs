using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Services.Ai;
using Netptune.Handlers.Relations.Queries;

namespace Netptune.Ai.Tools;

public sealed class UnlinkTasksAction : IAiToolAction
{
    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public UnlinkTasksAction(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string ChangeName => "propose_unlink_tasks";

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Tasks.Update };

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var systemId = AiToolSchema.GetString(arguments, "systemId")?.Trim();
        var hasSystemId = !string.IsNullOrWhiteSpace(systemId);

        if (!hasSystemId)
        {
            return AiToolExecution.Failed("A systemId is required.");
        }

        var relationId = AiToolSchema.GetInt(arguments, "relationId");

        if (!relationId.HasValue)
        {
            return AiToolExecution.Failed("A relationId is required.");
        }

        var relations = await Mediator.Send(new GetTaskRelationsQuery(systemId!), cancellationToken);

        if (relations is null)
        {
            return AiToolExecution.Failed($"Task {systemId} was not found in this workspace.");
        }

        var relation = relations.FirstOrDefault(item => item.Id == relationId.Value);

        if (relation is null)
        {
            return AiToolExecution.Failed($"Task {systemId} has no relation with id {relationId}.");
        }

        var related = $"{relation.RelatedTask.SystemId} · {relation.RelatedTask.Name}";
        var payload = new { relationId = relation.Id };

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = ChangeName,
            EntityType = "task",
            EntityId = relation.RelatedTask.Id,
            Summary = Localized.Format(AppText.AiSummaryUnlinkTasks, systemId, related),
            Fields =
            [
                AiChangeFields.Values(
                    relation.RelationTypeName,
                    AiChangeValueKind.Task,
                    [AiChangeFields.Task(relation.RelatedTask.Id, relation.RelatedTask.SystemId, relation.RelatedTask.Name)],
                    []),
            ],
            Payload = JsonSerializer.SerializeToDocument(payload),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed removing the {relation.RelationTypeName.ToLowerInvariant()} link between {systemId} and {related}. "
            + "Nothing has been applied yet — the user must review and apply the change.");
    }
}
