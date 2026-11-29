using Netptune.Core.Entities;

namespace Netptune.SeedData.Automations.Runs;

public sealed record RunTrigger
{
    public required AutomationRule Rule { get; init; }

    public required ProjectTask Task { get; init; }

    public required string IdempotencyKey { get; init; }

    public required DateTime TriggeredAt { get; init; }

    public Guid? CorrelationId { get; init; }

    public Guid? CausationEventId { get; init; }

    public string? InitiatingUserId { get; init; }
}
