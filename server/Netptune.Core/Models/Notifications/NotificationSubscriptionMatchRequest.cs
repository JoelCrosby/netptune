using System.Text.Json;

using Netptune.Core.Enums;

namespace Netptune.Core.Models.Notifications;

public sealed record NotificationSubscriptionMatchRequest
{
    public required int WorkspaceId { get; init; }

    public required EntityType EntityType { get; init; }

    public required int EntityId { get; init; }

    public required ActivityType ActivityType { get; init; }

    // The event record payload, when one is available. Merged activity entries carry no per-event
    // payload, and without it a task event can only be read as a change within its current scopes.
    public JsonElement? Payload { get; init; }
}
