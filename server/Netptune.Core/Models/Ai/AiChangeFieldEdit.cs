namespace Netptune.Core.Models.Ai;

public sealed record AiChangeFieldEdit
{
    public required string Name { get; init; }

    public string? Value { get; init; }

    public List<string>? Values { get; init; }

    public decimal? Number { get; init; }
}
