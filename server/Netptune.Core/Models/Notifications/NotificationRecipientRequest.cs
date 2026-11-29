using Netptune.Core.Enums;

namespace Netptune.Core.Models.Notifications;

public sealed record NotificationRecipientRequest
{
    public IEnumerable<string>? RequestedUserIds { get; init; }

    public required IReadOnlyCollection<string> WorkspaceUserIds { get; init; }

    public required string? ActorUserId { get; init; }

    public int WorkspaceId { get; init; }

    public ActivityType ActivityType { get; init; }

    public bool ExcludeActor { get; init; } = true;
}
