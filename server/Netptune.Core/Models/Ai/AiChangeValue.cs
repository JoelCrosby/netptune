namespace Netptune.Core.Models.Ai;

public sealed record AiChangeValue
{
    public required string Display { get; init; }

    public string? Id { get; init; }

    public string? Color { get; init; }

    public string? PictureUrl { get; init; }
}
