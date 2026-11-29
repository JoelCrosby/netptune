using Netptune.Core.Enums;

namespace Netptune.Core.Models.Pins;

public sealed record PinWriteRights
{
    public static readonly PinWriteRights None = new()
    {
        Board = false,
        Project = false,
        Workspace = false,
    };

    public required bool Board { get; init; }

    public required bool Project { get; init; }

    public required bool Workspace { get; init; }

    public bool For(TaskPinScope scope) => scope switch
    {
        TaskPinScope.Board => Board,
        TaskPinScope.Project => Project,
        TaskPinScope.Workspace => Workspace,
        _ => true,
    };
}
