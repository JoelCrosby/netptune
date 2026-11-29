using Netptune.Core.Enums;

namespace Netptune.Core.Models.Notifications;

public readonly record struct NotificationScopeKey(NotificationScope Scope, int EntityId);
