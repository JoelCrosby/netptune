using System.Globalization;
using System.Text.Json;

using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Preferences;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class UserPreferenceSeeder : ISeeder
{
    private const string HiddenComponentLibraryColumn = "Documentation";

    private static readonly PreferenceDefinitionRegistry Registry = new();

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var loginUser = context.Users[0];
        var acme = context.WorkspaceBySlug("acme-corp");
        var componentBoard = context.DefaultBoardOf(context.ProjectByKey("CMP"));
        var hiddenGroup = context.BoardGroups.Single(group =>
            group.Board == componentBoard &&
            group.Name == HiddenComponentLibraryColumn);
        var hiddenGroupIds = new Dictionary<string, int[]>
        {
            [componentBoard.Id.ToString(CultureInfo.InvariantCulture)] = [hiddenGroup.Id],
        };
        var pinnedViewIds = context.TaskViews
            .Where(view => view.Name is TaskViewSeeder.Overdue or TaskViewSeeder.MyOpenWork)
            .Select(view => view.Id)
            .ToArray();
        var updatedAt = context.Now.AddDays(-6);
        var componentWorkspaceId = componentBoard.WorkspaceId;
        var estimateNotificationKey = PreferenceKeys.NotificationEvent(ActivityType.ModifyEstimate);

        context.UserPreferences.AddRange(
        [
            Preference(loginUser, null, PreferenceKeys.AppearanceTheme, "dark", updatedAt),
            Preference(loginUser, componentWorkspaceId, PreferenceKeys.BoardHiddenGroupIds, hiddenGroupIds, updatedAt),
            Preference(loginUser, null, PreferenceKeys.CommandPaletteRecentItemsScope, "global", updatedAt),
            Preference(loginUser, null, estimateNotificationKey, false, updatedAt),
            Preference(loginUser, acme.Id, PreferenceKeys.ViewsPinnedIds, pinnedViewIds, updatedAt),
        ]);

        await dbContext.UserPreferenceValues.AddRangeAsync(context.UserPreferences, ct);
    }

    private static UserPreferenceValue Preference<TValue>(
        AppUser user,
        int? workspaceId,
        string key,
        TValue value,
        DateTime updatedAt)
    {
        var document = JsonSerializer.SerializeToDocument(value);

        EnsureValid(key, workspaceId, document);

        return new UserPreferenceValue
        {
            UserId = user.Id,
            WorkspaceId = workspaceId,
            Key = key,
            Value = document,
            CreatedAt = updatedAt,
            UpdatedAt = updatedAt,
        };
    }

    private static void EnsureValid(string key, int? workspaceId, JsonDocument value)
    {
        var definition = Registry.Find(key);
        var scope = workspaceId is null ? PreferenceScopes.Global : PreferenceScopes.Workspace;
        var isValid = definition is not null
            && PreferenceValueValidator.IsValid(definition, scope, value.RootElement, workspaceId);

        if (!isValid)
        {
            throw new InvalidOperationException($"Seeded preference '{key}' is not a value the app would accept.");
        }
    }
}
