using Netptune.Core.Models.Notifications;

namespace Netptune.Core.Services.Notifications;

public interface INotificationSubscriptionMatcher
{
    Task<NotificationSubscriptionFanOut> Build(IReadOnlyCollection<NotificationSubscriptionMatchRequest> requests, CancellationToken cancellationToken);
}
