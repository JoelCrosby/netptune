using System.Text.Json;

using Netptune.Core.Entities;

namespace Netptune.Core.Models.Notifications;

public static class NotificationPreferences
{
    public static bool IsEnabled(IEnumerable<UserPreferenceValue> values, int workspaceId)
    {
        var valuesList = values.ToList();
        var effectiveValue = valuesList.FirstOrDefault(value => value.WorkspaceId == workspaceId)
            ?? valuesList.FirstOrDefault(value => value.WorkspaceId is null);

        return effectiveValue is null || effectiveValue.Value.RootElement.ValueKind is not JsonValueKind.False;
    }
}
