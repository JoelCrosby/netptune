namespace Netptune.Core.Requests;

public sealed record GetTaskViewTasksRequest
{
    public int? Page { get; init; }

    public int? PageSize { get; init; }

    public string? SortBy { get; init; }

    public string? SortDirection { get; init; }
}
