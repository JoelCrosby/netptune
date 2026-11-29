namespace Netptune.Core.Models.Ai;

public sealed record AiChangeField
{
    public required string Name { get; init; }

    public string? Before { get; init; }

    public string? After { get; init; }

    public AiChangeValueKind Kind { get; init; } = AiChangeValueKind.Text;

    public List<AiChangeValue>? BeforeValues { get; init; }

    public List<AiChangeValue>? AfterValues { get; init; }
}
