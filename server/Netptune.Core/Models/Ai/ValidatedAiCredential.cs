namespace Netptune.Core.Models.Ai;

public sealed record ValidatedAiCredential
{
    public required string Secret { get; init; }

    public required string Label { get; init; }

    public string? Model { get; init; }

    public string? ReviewModel { get; init; }
}
