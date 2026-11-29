using Netptune.Core.Enums;

namespace Netptune.SeedData.Events;

public sealed record SeedEventOccurrence(
    string ActorUserId,
    DateTime OccurredAt,
    EventOriginType OriginType = EventOriginType.User);
