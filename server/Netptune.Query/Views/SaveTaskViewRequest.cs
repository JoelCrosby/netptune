namespace Netptune.Query.Views;

public sealed record SaveTaskViewRequest
{
    public int? Id { get; init; }

    public required string Name { get; init; }

    public string? Description { get; init; }

    public string? Icon { get; init; }

    public bool IsShared { get; init; }

    public required TaskViewDefinition Definition { get; init; }
}
