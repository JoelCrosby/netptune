using Netptune.Core.Enums;

namespace Netptune.SeedData.Events;

public sealed record SeedEventSubject(int WorkspaceId, EntityType EntityType, int EntityId);
