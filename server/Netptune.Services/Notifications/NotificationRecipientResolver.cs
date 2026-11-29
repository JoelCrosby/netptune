using System.Text.Json;

using Netptune.Core.Entities;
using Netptune.Core.Models.Notifications;
using Netptune.Core.Preferences;
using Netptune.Core.Services.Notifications;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Notifications;

public sealed class NotificationRecipientResolver : INotificationRecipientResolver
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public NotificationRecipientResolver(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    public async Task<List<string>> Resolve(NotificationRecipientRequest request, CancellationToken cancellationToken)
    {
        var candidates = request.RequestedUserIds?
            .Where(userId => request.WorkspaceUserIds.Contains(userId))
            .Where(userId => !request.ExcludeActor || userId != request.ActorUserId)
            .Distinct()
            .ToList() ?? [];

        if (candidates.Count == 0)
        {
            return candidates;
        }

        var key = PreferenceKeys.NotificationEvent(request.ActivityType);
        var values = await UnitOfWork.UserPreferences.GetValues(
            candidates,
            key,
            request.WorkspaceId,
            cancellationToken);
        var valuesByUser = values.ToLookup(value => value.UserId);

        return candidates
            .Where(userId => IsEnabled(valuesByUser[userId], request.WorkspaceId))
            .ToList();
    }

    private static bool IsEnabled(IEnumerable<UserPreferenceValue> values, int workspaceId)
    {
        var valuesList = values.ToList();
        var effectiveValue = valuesList.FirstOrDefault(value => value.WorkspaceId == workspaceId)
            ?? valuesList.FirstOrDefault(value => value.WorkspaceId is null);

        return effectiveValue is null || effectiveValue.Value.RootElement.ValueKind is not JsonValueKind.False;
    }
}
