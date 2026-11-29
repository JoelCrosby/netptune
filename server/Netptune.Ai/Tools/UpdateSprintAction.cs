using System.Globalization;
using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Services.Ai;

namespace Netptune.Ai.Tools;

public sealed class UpdateSprintAction : IAiToolAction
{
    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public UpdateSprintAction(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string ChangeName => "propose_update_sprint";

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Sprints.Update };

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var sprintId = AiToolSchema.GetInt(arguments, "sprintId");

        if (!sprintId.HasValue)
        {
            return AiToolExecution.Failed("A sprintId is required.");
        }

        var sprint = await AiSprintLookup.Find(Mediator, sprintId.Value, cancellationToken);

        if (sprint is null)
        {
            return AiToolExecution.Failed($"Sprint {sprintId} is not in this workspace.");
        }

        var isCompleted = sprint.Status == SprintStatus.Completed;

        if (isCompleted)
        {
            return AiToolExecution.Failed($"Sprint “{sprint.Name}” is completed and can no longer be edited.");
        }

        var startText = AiToolSchema.GetString(arguments, "startDate");
        var endText = AiToolSchema.GetString(arguments, "endDate");
        var startDate = ParseDate(startText);
        var endDate = ParseDate(endText);
        var hasUnreadableStart = startText is not null && startDate is null;
        var hasUnreadableEnd = endText is not null && endDate is null;

        if (hasUnreadableStart || hasUnreadableEnd)
        {
            return AiToolExecution.Failed("Sprint dates must be supplied as YYYY-MM-DD.");
        }

        var resultingStart = startDate ?? DateOnly.FromDateTime(sprint.StartDate);
        var resultingEnd = endDate ?? DateOnly.FromDateTime(sprint.EndDate);
        var endsBeforeItStarts = resultingEnd < resultingStart;

        if (endsBeforeItStarts)
        {
            return AiToolExecution.Failed("The sprint end date must not fall before its start date.");
        }

        var fields = new List<AiChangeField>();
        var payload = new Dictionary<string, object> { ["sprintId"] = sprint.Id };
        var name = AiToolSchema.GetString(arguments, "name")?.Trim();
        var goal = AiToolSchema.GetString(arguments, "goal");

        AddChangedField(fields, payload, "name", sprint.Name, name);
        AddChangedField(fields, payload, "goal", sprint.Goal, goal);
        AddChangedDate(fields, payload, "startDate", DateOnly.FromDateTime(sprint.StartDate), startDate);
        AddChangedDate(fields, payload, "endDate", DateOnly.FromDateTime(sprint.EndDate), endDate);

        if (fields.Count == 0)
        {
            return AiToolExecution.Failed("No changes were supplied for this sprint.");
        }

        var changedNames = AiFieldNames.Describe(fields);

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = ChangeName,
            EntityType = "sprint",
            EntityId = sprint.Id,
            Summary = Localized.Format(AppText.AiSummaryUpdateSprint, changedNames, sprint.Name),
            Fields = fields,
            Payload = JsonSerializer.SerializeToDocument(payload),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed updating sprint {sprint.Id}. "
            + "Nothing has been applied yet — the user must review and apply the change.");
    }

    private static DateOnly? ParseDate(string? raw)
    {
        var isParsed = DateOnly.TryParse(raw, out var parsed);

        return isParsed ? parsed : null;
    }

    private static void AddChangedDate(
        List<AiChangeField> fields,
        Dictionary<string, object> payload,
        string name,
        DateOnly before,
        DateOnly? after)
    {
        var isUnchanged = !after.HasValue || after.Value == before;

        if (isUnchanged)
        {
            return;
        }

        fields.Add(AiChangeFields.Date(name, before, after));
        payload[name] = after!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static void AddChangedField(
        List<AiChangeField> fields,
        Dictionary<string, object> payload,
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
        payload[name] = after!;
    }
}
