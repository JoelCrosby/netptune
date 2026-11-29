using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Encoding;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Requests;
using Netptune.Core.Services.Ai;
using Netptune.Handlers.Statuses.Queries;

namespace Netptune.Ai.Tools;

public sealed class UpdateStatusAction : IAiToolAction
{
    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public UpdateStatusAction(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string ChangeName => "propose_update_status";

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Statuses.Manage };

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var statusId = AiToolSchema.GetInt(arguments, "statusId");

        if (!statusId.HasValue)
        {
            return AiToolExecution.Failed("A statusId is required.");
        }

        var statuses = await Mediator.Send(new GetStatusesQuery(new StatusFilter()), cancellationToken) ?? [];
        var status = statuses.FirstOrDefault(item => item.Id == statusId.Value);

        if (status is null)
        {
            return AiToolExecution.Failed($"Status {statusId} is not in this workspace.");
        }

        var fields = new List<AiChangeField>();
        var payload = new Dictionary<string, object> { ["statusId"] = status.Id };
        var name = AiToolSchema.GetString(arguments, "name")?.Trim();
        var isRenamed = !string.IsNullOrWhiteSpace(name) && !string.Equals(name, status.Name, StringComparison.Ordinal);

        if (isRenamed)
        {
            var key = name!.ToUrlSlug();
            var hasKey = !string.IsNullOrWhiteSpace(key);

            if (!hasKey)
            {
                return AiToolExecution.Failed("A status name needs at least one letter or digit.");
            }

            var clash = statuses.FirstOrDefault(item => item.Id != status.Id && item.Key == key);

            if (clash is not null)
            {
                return AiToolExecution.Failed($"A status named \"{clash.Name}\" already exists.");
            }

            fields.Add(AiChangeFields.Text("name", status.Name, name));
            payload["name"] = name!;
        }

        var rawCategory = AiToolSchema.GetString(arguments, "category");
        var hasCategory = !string.IsNullOrWhiteSpace(rawCategory);

        if (hasCategory)
        {
            var isKnownCategory = AiToolSchema.TryParseEnum<StatusCategory>(rawCategory, out var category);

            if (!isKnownCategory)
            {
                return AiToolExecution.Failed("The category must be New, Backlog, Todo, Active, Done or Inactive.");
            }

            if (category != status.Category)
            {
                var beforeCategory = LocalizedEnum.Label(status.Category);
                var afterCategory = LocalizedEnum.Label(category);

                fields.Add(AiChangeFields.Text("category", beforeCategory, afterCategory));
                payload["category"] = category.ToString();
            }
        }

        AddChangedField(fields, payload, "description", status.Description, AiToolSchema.GetString(arguments, "description"));
        AddChangedField(fields, payload, "color", status.Color, AiToolSchema.GetString(arguments, "color"));

        if (fields.Count == 0)
        {
            return AiToolExecution.Failed("No changes were supplied for this status.");
        }

        var changedNames = AiFieldNames.Describe(fields);

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = ChangeName,
            EntityType = "status",
            EntityId = status.Id,
            Summary = Localized.Format(AppText.AiSummaryUpdateStatus, changedNames, status.Name),
            Fields = fields,
            Payload = JsonSerializer.SerializeToDocument(payload),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed updating status {status.Id}. "
            + "Nothing has been applied yet — the user must review and apply the change.");
    }

    private static void AddChangedField(
        List<AiChangeField> fields,
        Dictionary<string, object> payload,
        string name,
        string? before,
        string? after)
    {
        var value = after?.Trim();
        var hasValue = !string.IsNullOrWhiteSpace(value);

        if (!hasValue)
        {
            return;
        }

        var isUnchanged = string.Equals(before, value, StringComparison.Ordinal);

        if (isUnchanged)
        {
            return;
        }

        fields.Add(AiChangeFields.Text(name, before, value));
        payload[name] = value!;
    }
}
