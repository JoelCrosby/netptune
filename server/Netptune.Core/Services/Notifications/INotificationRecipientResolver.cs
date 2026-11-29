using Netptune.Core.Models.Notifications;

namespace Netptune.Core.Services.Notifications;

public interface INotificationRecipientResolver
{
    Task<List<string>> Resolve(NotificationRecipientRequest request, CancellationToken cancellationToken);
}
