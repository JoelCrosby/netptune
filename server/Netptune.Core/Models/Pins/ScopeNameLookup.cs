using Netptune.Core.Enums;

namespace Netptune.Core.Models.Pins;

public sealed record ScopeNameLookup
{
    public required Dictionary<int, string> Boards { get; init; }

    public required Dictionary<int, string> Projects { get; init; }

    public required string WorkspaceName { get; init; }

    public string Resolve(TaskPinScope scope, int scopeEntityId) => scope switch
    {
        TaskPinScope.Board => Boards.GetValueOrDefault(scopeEntityId, string.Empty),
        TaskPinScope.Project => Projects.GetValueOrDefault(scopeEntityId, string.Empty),
        _ => WorkspaceName,
    };
}
