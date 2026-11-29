using System.Text.Json;

using Netptune.Core.Enums;
using Netptune.Core.Models.Ai;

namespace Netptune.Ai.Execution;

public sealed record AiChangeDraft
{
    public required string ToolName { get; init; }

    public required string EntityType { get; init; }

    public int? EntityId { get; init; }

    public string? RefKey { get; init; }

    public required string Summary { get; init; }

    public List<AiChangeField> Fields { get; init; } = [];

    public required JsonDocument Payload { get; init; }

    public AiChangeValidationStatus ValidationStatus { get; init; }

    public string? ValidationMessage { get; init; }
}
