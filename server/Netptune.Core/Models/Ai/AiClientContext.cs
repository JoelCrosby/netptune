namespace Netptune.Core.Models.Ai;

public sealed record AiClientContext
{
    public string? View { get; init; }

    public int? ProjectId { get; init; }

    public string? ProjectName { get; init; }

    public int? BoardId { get; init; }

    public string? BoardName { get; init; }

    public int? SprintId { get; init; }

    public string? SprintName { get; init; }

    public string? TaskSystemId { get; init; }

    public string? TaskName { get; init; }

    public string? PageSlug { get; init; }

    public string? PageTitle { get; init; }

    public string? PageSelection { get; init; }
}
