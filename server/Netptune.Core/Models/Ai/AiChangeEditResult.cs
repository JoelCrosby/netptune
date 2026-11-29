using System.Text.Json;

namespace Netptune.Core.Models.Ai;

public sealed record AiChangeEditResult
{
    public string? Error { get; init; }

    public string Summary { get; init; } = string.Empty;

    public JsonDocument Fields { get; init; } = JsonDocument.Parse("[]");

    public JsonDocument Payload { get; init; } = JsonDocument.Parse("{}");

    public bool IsSuccess => Error is null;
}
