using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Services.Ai;
using Netptune.Handlers.Relations.Queries;
using Netptune.Handlers.RelationTypes.Queries;
using Netptune.Handlers.Tasks.Queries;

namespace Netptune.Ai.Tools;

public sealed class LinkTasksAction : IAiToolAction
{
    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public LinkTasksAction(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string ChangeName => "propose_link_tasks";

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Tasks.Update };

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var relation = await ResolveRelationType(arguments, cancellationToken);

        if (relation.Error is not null)
        {
            return AiToolExecution.Failed(relation.Error);
        }

        var stated = await ResolveEnd(arguments, "taskId", "taskRef", cancellationToken);

        if (stated.Error is not null)
        {
            return AiToolExecution.Failed(stated.Error);
        }

        var related = await ResolveEnd(arguments, "relatedTaskId", "relatedTaskRef", cancellationToken);

        if (related.Error is not null)
        {
            return AiToolExecution.Failed(related.Error);
        }

        var isSameExistingTask = stated.TaskId.HasValue && stated.TaskId == related.TaskId;
        var isSamePendingTask = stated.RefKey is not null && stated.RefKey == related.RefKey;
        var isSameTask = isSameExistingTask || isSamePendingTask;

        if (isSameTask)
        {
            return AiToolExecution.Failed("A task cannot be linked to itself.");
        }

        var (source, target) = relation.IsInverse ? (related, stated) : (stated, related);
        var violation = await FindViolation(relation, source, target, cancellationToken);

        if (violation is not null)
        {
            return AiToolExecution.Failed(violation);
        }

        var payload = new
        {
            sourceSystemId = source.SystemId,
            sourceRef = source.RefKey,
            targetSystemId = target.SystemId,
            targetRef = target.RefKey,
            relationTypeId = relation.RelationTypeId,
            relationTypeRef = relation.RefKey,
        };

        var relationLabel = relation.Label.ToLowerInvariant();
        var summary = Localized.Format(AppText.AiSummaryLinkTasks, source.Label, relationLabel, target.Label);

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = ChangeName,
            EntityType = "task",
            EntityId = source.TaskId,
            Summary = summary,
            Fields =
            [
                AiChangeFields.Values(
                    relation.Label,
                    AiChangeValueKind.Task,
                    [],
                    [AiChangeFields.Task(target.TaskId, null, target.Label)]),
            ],
            Payload = JsonSerializer.SerializeToDocument(payload),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed linking {source.Label} to {target.Label}. "
            + "Nothing has been applied yet — the user must review and apply the change.");
    }

    private async Task<string?> FindViolation(
        LinkRelation relation,
        LinkEnd source,
        LinkEnd target,
        CancellationToken cancellationToken)
    {
        var isEveryEndExisting = relation.RelationTypeId.HasValue && source.TaskId.HasValue && target.TaskId.HasValue;

        if (!isEveryEndExisting)
        {
            return null;
        }

        var query = new FindTaskRelationViolationQuery(
            relation.RelationTypeId!.Value,
            source.TaskId!.Value,
            target.TaskId!.Value);

        return await Mediator.Send(query, cancellationToken);
    }

    private sealed record LinkRelation
    {
        public int? RelationTypeId { get; init; }

        public string? RefKey { get; init; }

        public string Label { get; init; } = string.Empty;

        public bool IsInverse { get; init; }

        public string? Error { get; init; }

        public static LinkRelation Failed(string error)
        {
            return new LinkRelation { Error = error };
        }
    }

    private async Task<LinkRelation> ResolveRelationType(JsonElement arguments, CancellationToken cancellationToken)
    {
        var relationTypeRef = AiPendingReference.Read(arguments, "relationTypeRef");

        if (relationTypeRef is not null)
        {
            var pending = AiPendingReference.Find(ChangeSet, relationTypeRef, AiRelationTypeLookup.EntityType);

            if (pending is null)
            {
                return LinkRelation.Failed(AiPendingReference.Missing(relationTypeRef, "relation type"));
            }

            var proposedName = CreateRelationTypeAction.ReadProposedName(pending);

            return new LinkRelation { RefKey = relationTypeRef, Label = proposedName ?? "related to" };
        }

        var relationTypes = await Mediator.Send(new GetRelationTypesQuery(), cancellationToken);

        if (relationTypes is null)
        {
            return LinkRelation.Failed("Relation types could not be read.");
        }

        var relationTypeId = AiToolSchema.GetInt(arguments, "relationTypeId");

        if (relationTypeId.HasValue)
        {
            var byId = relationTypes.FirstOrDefault(relationType => relationType.Id == relationTypeId.Value);

            if (byId is null)
            {
                return LinkRelation.Failed(
                    $"Relation type {relationTypeId} is not in this workspace. "
                    + AiRelationTypeLookup.Describe(relationTypes));
            }

            return new LinkRelation { RelationTypeId = byId.Id, Label = byId.Name };
        }

        var name = AiToolSchema.GetString(arguments, "relationType")?.Trim();
        var hasName = !string.IsNullOrWhiteSpace(name);

        if (!hasName)
        {
            return LinkRelation.Failed($"A relationType is required. {AiRelationTypeLookup.Describe(relationTypes)}");
        }

        var match = AiRelationTypeLookup.Match(relationTypes, name!);

        if (match is null)
        {
            return LinkRelation.Failed(
                $"“{name}” is not a relation type in this workspace. {AiRelationTypeLookup.Describe(relationTypes)}");
        }

        return new LinkRelation
        {
            RelationTypeId = match.RelationType.Id,
            Label = match.RelationType.Name,
            IsInverse = match.IsInverse,
        };
    }

    private sealed record LinkEnd
    {
        public int? TaskId { get; init; }

        public string? SystemId { get; init; }

        public string? RefKey { get; init; }

        public string Label { get; init; } = string.Empty;

        public string? Error { get; init; }

        public static LinkEnd Failed(string error)
        {
            return new LinkEnd { Error = error };
        }
    }

    private async Task<LinkEnd> ResolveEnd(
        JsonElement arguments,
        string idName,
        string refName,
        CancellationToken cancellationToken)
    {
        var taskRef = AiPendingReference.Read(arguments, refName);

        if (taskRef is not null)
        {
            var pending = AiPendingReference.Find(ChangeSet, taskRef, "task");

            if (pending is null)
            {
                return LinkEnd.Failed(AiPendingReference.Missing(taskRef, "task"));
            }

            return new LinkEnd { RefKey = taskRef, Label = AiPendingReference.ProposedName(pending) };
        }

        var taskId = AiToolSchema.GetInt(arguments, idName);

        if (!taskId.HasValue)
        {
            return LinkEnd.Failed($"A {idName} or {refName} is required.");
        }

        var task = await Mediator.Send(new GetTaskQuery(taskId.Value), cancellationToken);

        if (task is null)
        {
            return LinkEnd.Failed($"Task {taskId} was not found in this workspace.");
        }

        return new LinkEnd { TaskId = task.Id, SystemId = task.SystemId, Label = $"{task.SystemId} · {task.Name}" };
    }
}
