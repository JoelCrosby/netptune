using Netptune.Core.Enums;

namespace Netptune.Core.Requests;

public sealed record UpsertNotificationSubscriptionRequest
{
    public required NotificationScope Scope { get; init; }

    public required int ScopeEntityId { get; init; }

    public required NotificationSubscriptionEvents Events { get; init; }
}
