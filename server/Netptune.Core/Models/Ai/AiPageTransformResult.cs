namespace Netptune.Core.Models.Ai;

public sealed record AiPageTransformResult
{
    public string Text { get; init; } = string.Empty;

    public string Model { get; init; } = string.Empty;

    public AiUsage Usage { get; init; } = new();
}
