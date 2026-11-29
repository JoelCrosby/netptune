using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Handlers.Projects.Queries;

namespace Netptune.Ai.Tools;

public sealed class CreateProjectAction : IAiToolAction
{
    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public CreateProjectAction(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string ChangeName => "propose_create_project";

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Projects.Create };

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var name = AiToolSchema.GetString(arguments, "name")?.Trim();
        var hasName = !string.IsNullOrWhiteSpace(name);

        if (!hasName)
        {
            return AiToolExecution.Failed("A project name is required.");
        }

        var projects = await Mediator.Send(new GetProjectsQuery(), cancellationToken);
        var existing = projects.FirstOrDefault(project =>
            string.Equals(project.Name, name, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            return AiToolExecution.Failed($"A project named \"{existing.Name}\" already exists.");
        }

        var refKey = ChangeSet.CreateRefKey();
        var description = AiToolSchema.GetString(arguments, "description");
        var repositoryUrl = AiToolSchema.GetString(arguments, "repositoryUrl");
        var fields = new List<AiChangeField> { new() { Name = "name", After = name } };

        AiToolSchema.AddOptionalField(fields, "description", description);
        AiToolSchema.AddOptionalField(fields, "repositoryUrl", repositoryUrl);

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = ChangeName,
            EntityType = "project",
            RefKey = refKey,
            Summary = Localized.Format(AppText.AiSummaryCreateProject, name),
            Fields = fields,
            Payload = JsonDocument.Parse(arguments.GetRawText()),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed creating project \"{name}\" as {refKey}. Pass that handle as projectRef to put tasks, "
            + "sprints or boards in it. Nothing has been applied yet — the user must review and apply the change.");
    }
}
