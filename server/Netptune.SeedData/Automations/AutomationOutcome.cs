using Netptune.Core.Entities;
using Netptune.Core.Enums;

namespace Netptune.SeedData.Automations;

public sealed record AutomationOutcome
{
    public required AutomationOutcomeKind Kind { get; init; }

    public required AutomationRun Run { get; init; }

    public required AutomationActionResult Result { get; init; }

    public required ProjectTask Task { get; init; }

    public required DateTime OccurredAt { get; init; }

    public Comment? Comment { get; init; }

    public ProjectTask? CreatedTask { get; init; }

    public Flag? Flag { get; init; }

    public TaskPriority? PreviousPriority { get; init; }

    public string? Message { get; init; }

    public List<string> RecipientUserIds { get; init; } = [];

    public ScheduledAutomationAction? ScheduledAction { get; init; }
}
