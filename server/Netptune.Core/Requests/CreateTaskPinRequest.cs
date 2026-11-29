using Netptune.Core.Enums;

namespace Netptune.Core.Requests;

public sealed record CreateTaskPinRequest
{
    public required int TaskId { get; init; }

    public required TaskPinScope Scope { get; init; }

    public int? ScopeEntityId { get; init; }
}
