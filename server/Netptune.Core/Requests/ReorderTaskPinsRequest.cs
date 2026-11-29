namespace Netptune.Core.Requests;

public sealed record TaskPinOrder(int Id, double SortOrder);

public sealed record ReorderTaskPinsRequest
{
    public required List<TaskPinOrder> Items { get; init; }
}
