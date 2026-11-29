namespace Netptune.Core.Models.Pins;

public sealed record PinProjectionScope
{
    public required int WorkspaceId { get; init; }

    public required string? UserId { get; init; }

    public required PinWriteRights Rights { get; init; }
}
