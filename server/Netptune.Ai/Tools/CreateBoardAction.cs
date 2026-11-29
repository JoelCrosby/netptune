using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Encoding;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Handlers.Boards.Queries;

namespace Netptune.Ai.Tools;

public sealed class CreateBoardAction : IAiToolAction
{
    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public CreateBoardAction(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string ChangeName => "propose_create_board";

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Boards.Create };

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var name = AiToolSchema.GetString(arguments, "name")?.Trim();
        var identifier = AiToolSchema.GetString(arguments, "identifier")?.Trim().ToUrlSlug();
        var hasName = !string.IsNullOrWhiteSpace(name);
        var hasIdentifier = !string.IsNullOrWhiteSpace(identifier);

        if (!hasName || !hasIdentifier)
        {
            return AiToolExecution.Failed("A board name and identifier are required.");
        }

        var parent = await AiParentLookup.Project(Mediator, ChangeSet, arguments, cancellationToken);

        if (parent.Error is not null)
        {
            return AiToolExecution.Failed(parent.Error);
        }

        var project = parent.Parent!;

        var uniqueness = await Mediator.Send(new IsBoardIdentifierUniqueQuery(identifier!), cancellationToken);
        var isTaken = uniqueness.Payload?.IsUnique == false;

        if (isTaken)
        {
            return AiToolExecution.Failed($"The board identifier \"{identifier}\" is already in use.");
        }

        var fields = new List<AiChangeField>
        {
            new() { Name = "name", After = name },
            new() { Name = "identifier", After = identifier },
            new() { Name = "project", After = project.Name },
        };

        var refKey = ChangeSet.CreateRefKey();

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = ChangeName,
            EntityType = "board",
            RefKey = refKey,
            Summary = Localized.Format(AppText.AiSummaryCreateBoard, name, project.Name),
            Fields = fields,
            Payload = JsonDocument.Parse(arguments.GetRawText()),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed creating board \"{name}\" as {refKey}. Nothing has been applied yet — the user must review and apply the change.");
    }
}
