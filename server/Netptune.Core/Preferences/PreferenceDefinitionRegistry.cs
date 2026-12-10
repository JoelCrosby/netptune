using System.Text.Json;

using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Activity;

namespace Netptune.Core.Preferences;

public interface IPreferenceDefinitionRegistry
{
    IReadOnlyList<PreferenceDefinitionGroup> GetGroups();

    PreferenceDefinition? Find(string key);
}

public sealed class PreferenceDefinitionRegistry : IPreferenceDefinitionRegistry
{
    private readonly IReadOnlyList<PreferenceGroupDefinition> Groups =
    [
        new()
        {
            Key = "appearance",
            Label = "Appearance",
            Order = 5,
        },
        new()
        {
            Key = "commandPalette",
            Label = "Command Palette",
            Order = 10,
        },
        new()
        {
            Key = "boards",
            Label = "Boards",
            Order = 15,
        },
        new()
        {
            Key = "views",
            Label = "Views",
            Order = 18,
        },
        new()
        {
            Key = "assistant",
            Label = "Assistant",
            Order = 19,
        },
        new()
        {
            Key = "workspace",
            Label = "Workspace",
            Order = 25,
        },
        new()
        {
            Key = "notifications",
            Label = "Notifications",
            Order = 20,
        },
    ];

    private readonly IReadOnlyList<PreferenceDefinition> Definitions =
    [
        new()
        {
            Key = PreferenceKeys.AppearanceTheme,
            GroupKey = "appearance",
            Label = "Theme",
            ControlType = "select",
            ValueType = "string",
            DefaultValue = JsonSerializer.SerializeToElement("light"),
            AllowedScopes = [PreferenceScopes.Global],
            Options =
            [
                new() { Value = "light", Label = "Light" },
                new() { Value = "dark", Label = "Dark" },
            ],
            Order = 10,
        },
        new()
        {
            Key = PreferenceKeys.AppearanceTaskDetailLayout,
            GroupKey = "appearance",
            Label = "Task detail layout",
            ControlType = "select",
            ValueType = "string",
            DefaultValue = JsonSerializer.SerializeToElement("sections"),
            AllowedScopes = [PreferenceScopes.Global],
            Options =
            [
                new() { Value = "sections", Label = "Sections" },
                new() { Value = "document", Label = "Document" },
            ],
            Order = 20,
        },
        new()
        {
            Key = PreferenceKeys.AppearancePageWidth,
            GroupKey = "appearance",
            Label = "Page width",
            ControlType = "select",
            ValueType = "string",
            DefaultValue = JsonSerializer.SerializeToElement("centered"),
            AllowedScopes = [PreferenceScopes.Global],
            Options =
            [
                new() { Value = "centered", Label = "Centered" },
                new() { Value = "full", Label = "Full width" },
            ],
            Order = 30,
        },
        new()
        {
            Key = PreferenceKeys.AppearancePageContentWidth,
            GroupKey = "appearance",
            Label = "Pages content width",
            ControlType = "select",
            ValueType = "string",
            DefaultValue = JsonSerializer.SerializeToElement("centered"),
            AllowedScopes = [PreferenceScopes.Global],
            Options =
            [
                new() { Value = "centered", Label = "Readable width" },
                new() { Value = "full", Label = "Full width" },
            ],
            Order = 40,
        },
        new()
        {
            Key = PreferenceKeys.AppearanceLocale,
            GroupKey = "appearance",
            Label = "Language",
            ControlType = "hidden",
            ValueType = "string",
            DefaultValue = JsonSerializer.SerializeToElement(string.Empty),
            AllowedScopes = [PreferenceScopes.Global],
            Options = [.. AppLocales.Supported.Select(ToLocaleOption)],
            Internal = true,
            Order = 60,
        },
        new()
        {
            Key = PreferenceKeys.CommandPaletteRecentItemsScope,
            GroupKey = "commandPalette",
            Label = "Recent items scope",
            ControlType = "select",
            ValueType = "string",
            DefaultValue = JsonSerializer.SerializeToElement("workspace"),
            AllowedScopes = [PreferenceScopes.Global, PreferenceScopes.Workspace],
            Options =
            [
                new() { Value = "workspace", Label = "Current workspace" },
                new() { Value = "global", Label = "All workspaces" },
            ],
            Order = 10,
        },
        new()
        {
            Key = PreferenceKeys.BoardHiddenGroupIds,
            GroupKey = "boards",
            Label = "Hidden board groups",
            ControlType = "hidden",
            // Map of board id -> hidden board-group ids, so each board keeps its
            // own hidden set within a single workspace-scoped preference.
            ValueType = "number-array-map",
            DefaultValue = JsonSerializer.SerializeToElement(new Dictionary<string, int[]>()),
            AllowedScopes = [PreferenceScopes.Workspace],
            Internal = true,
            Order = 10,
        },
        new()
        {
            Key = PreferenceKeys.ViewsPinnedIds,
            GroupKey = "views",
            Label = "Pinned views",
            ControlType = "hidden",
            ValueType = "number-array",
            DefaultValue = JsonSerializer.SerializeToElement(Array.Empty<int>()),
            AllowedScopes = [PreferenceScopes.Workspace],
            Internal = true,
            Order = 10,
        },
        new()
        {
            Key = PreferenceKeys.BoardTaskSort,
            GroupKey = "boards",
            Label = "Board task sort",
            ControlType = "hidden",
            // Map of board id -> "field:direction" (e.g. "priority:desc"), so each
            // board keeps its own task sort within a single workspace-scoped preference.
            ValueType = "string-map",
            DefaultValue = JsonSerializer.SerializeToElement(new Dictionary<string, string>()),
            AllowedScopes = [PreferenceScopes.Workspace],
            Internal = true,
            Order = 20,
        },
        new()
        {
            Key = PreferenceKeys.BoardCardHiddenFields,
            GroupKey = "boards",
            Label = "Board card hidden fields",
            ControlType = "hidden",
            // Map of board id -> comma-separated card fields hidden on that board
            // (e.g. "sprint,files"), so each board keeps its own card display.
            ValueType = "string-map",
            DefaultValue = JsonSerializer.SerializeToElement(new Dictionary<string, string>()),
            AllowedScopes = [PreferenceScopes.Workspace],
            Internal = true,
            Order = 30,
        },
        new()
        {
            Key = PreferenceKeys.WorkspacesPinnedIds,
            GroupKey = "workspace",
            Label = "Pinned workspaces",
            ControlType = "hidden",
            // Ids of the workspaces the user pinned to the top of the workspace picker.
            // Global rather than workspace-scoped — the picker runs outside any workspace.
            ValueType = "number-array",
            DefaultValue = JsonSerializer.SerializeToElement(Array.Empty<int>()),
            AllowedScopes = [PreferenceScopes.Global],
            Internal = true,
            Order = 20,
        },
        new()
        {
            Key = PreferenceKeys.WorkspaceRecentIds,
            GroupKey = "workspace",
            Label = "Recent workspaces",
            ControlType = "hidden",
            // Ids of the workspaces the user visited most recently, newest first.
            // Drives the RECENT group in the sidebar workspace switcher.
            ValueType = "number-array",
            DefaultValue = JsonSerializer.SerializeToElement(Array.Empty<int>()),
            AllowedScopes = [PreferenceScopes.Global],
            Internal = true,
            Order = 15,
        },
        new()
        {
            Key = PreferenceKeys.WorkspaceLastVisited,
            GroupKey = "workspace",
            Label = "Last visited workspace",
            ControlType = "hidden",
            // Slug of the workspace the user was last in. Drives the redirect from a
            // blank url, and the badge on the workspace picker. Empty means none.
            ValueType = "string",
            DefaultValue = JsonSerializer.SerializeToElement(string.Empty),
            AllowedScopes = [PreferenceScopes.Global],
            Internal = true,
            Order = 10,
        },
        new()
        {
            Key = PreferenceKeys.AssistantModel,
            GroupKey = "assistant",
            Label = "Assistant model",
            ControlType = "hidden",
            ValueType = "string",
            DefaultValue = JsonSerializer.SerializeToElement<string?>(null),
            AllowedScopes = [PreferenceScopes.Global],
            Internal = true,
            Order = 10,
        },
        new()
        {
            Key = PreferenceKeys.AssistantEffort,
            GroupKey = "assistant",
            Label = "Assistant effort",
            ControlType = "hidden",
            ValueType = "number",
            DefaultValue = JsonSerializer.SerializeToElement<int?>(null),
            AllowedScopes = [PreferenceScopes.Global],
            Internal = true,
            Order = 20,
        },
        ..NotificationDefinitions(),
    ];

    private sealed record NotificationSection(PreferenceSection Section, IReadOnlyList<ActivityType> ActivityTypes);

    private static readonly IReadOnlyList<NotificationSection> NotificationSections =
    [
        new(
            new() { Key = "tasks", Label = "Task activity" },
            [
                ActivityType.Create,
                ActivityType.Modify,
                ActivityType.Delete,
                ActivityType.Restore,
                ActivityType.Move,
                ActivityType.Reorder,
                ActivityType.ModifyStatus,
                ActivityType.ModifyPriority,
                ActivityType.ModifyEstimate,
                ActivityType.ModifyDueDate,
                ActivityType.ModifyStartDate,
                ActivityType.ModifyName,
                ActivityType.ModifyDescription,
            ]),
        new(
            new() { Key = "people", Label = "People & access" },
            [
                ActivityType.Assign,
                ActivityType.Unassign,
                ActivityType.Mention,
                ActivityType.Invite,
                ActivityType.Remove,
                ActivityType.RoleChanged,
                ActivityType.PermissionChanged,
            ]),
        new(
            new() { Key = "comments", Label = "Comments" },
            [
                ActivityType.AddComment,
                ActivityType.ModifyComment,
                ActivityType.RemoveComment,
            ]),
        new(
            new() { Key = "attachments", Label = "Tags, links & files" },
            [
                ActivityType.AddTag,
                ActivityType.RemoveTag,
                ActivityType.AddRelation,
                ActivityType.RemoveRelation,
                ActivityType.AddFile,
                ActivityType.RemoveFile,
            ]),
        new(
            new() { Key = "workspace", Label = "Workspace & data" },
            [
                ActivityType.WorkspaceSettingsChanged,
                ActivityType.ImportCompleted,
                ActivityType.ImportFailed,
                ActivityType.ExportCompleted,
                ActivityType.ExportFailed,
                ActivityType.AutomationNotification,
            ]),
    ];

    private static readonly PreferenceSection OtherNotificationSection = new() { Key = "other", Label = "Other" };

    private static IEnumerable<PreferenceDefinition> NotificationDefinitions()
    {
        var notifiableActivityTypes = Enum.GetValues<ActivityType>()
            .Where(ActivityNotificationPolicy.IsNotifiable)
            .ToList();

        var sectionedActivityTypes = NotificationSections
            .SelectMany(section => section.ActivityTypes.Select(activityType => (section.Section, activityType)))
            .ToList();

        var unsectionedActivityTypes = notifiableActivityTypes
            .Except(sectionedActivityTypes.Select(entry => entry.activityType))
            .Select(activityType => (Section: OtherNotificationSection, activityType));

        var orderedActivityTypes = sectionedActivityTypes.Concat(unsectionedActivityTypes);

        return orderedActivityTypes.Select((entry, index) => new PreferenceDefinition
        {
            Key = PreferenceKeys.NotificationEvent(entry.activityType),
            GroupKey = "notifications",
            Section = entry.Section,
            Label = NotificationLabel(entry.activityType),
            ControlType = "toggle",
            ValueType = "boolean",
            DefaultValue = JsonSerializer.SerializeToElement(true),
            AllowedScopes = [PreferenceScopes.Global, PreferenceScopes.Workspace],
            Order = (index + 1) * 10,
        });
    }

    private static PreferenceOption ToLocaleOption(string locale)
    {
        return new PreferenceOption { Value = locale, Label = AppLocales.NativeNames[locale] };
    }

    private static string NotificationLabel(ActivityType activityType) => activityType switch
    {
        ActivityType.Create => "Created",
        ActivityType.Modify => "Updated",
        ActivityType.Delete => "Deleted",
        ActivityType.Assign => "Assigned",
        ActivityType.Move => "Moved",
        ActivityType.Reorder => "Reordered",
        ActivityType.ModifyName => "Name changed",
        ActivityType.ModifyDescription => "Description changed",
        ActivityType.ModifyStatus => "Status changed",
        ActivityType.Invite => "Invited",
        ActivityType.Remove => "Removed",
        ActivityType.PermissionChanged => "Permissions changed",
        ActivityType.Unassign => "Unassigned",
        ActivityType.AddTag => "Tag added",
        ActivityType.RemoveTag => "Tag removed",
        ActivityType.RoleChanged => "Role changed",
        ActivityType.WorkspaceSettingsChanged => "Workspace settings changed",
        ActivityType.Mention => "Mentioned",
        ActivityType.ModifyPriority => "Priority changed",
        ActivityType.ModifyEstimate => "Estimate changed",
        ActivityType.Restore => "Restored",
        ActivityType.AddRelation => "Relation added",
        ActivityType.RemoveRelation => "Relation removed",
        ActivityType.ModifyDueDate => "Due date changed",
        ActivityType.AddFile => "File added",
        ActivityType.RemoveFile => "File removed",
        ActivityType.ModifyStartDate => "Start date changed",
        ActivityType.AddComment => "Comment added",
        ActivityType.ModifyComment => "Comment changed",
        ActivityType.RemoveComment => "Comment removed",
        ActivityType.ImportCompleted => "Import completed",
        ActivityType.ImportFailed => "Import failed",
        ActivityType.ExportCompleted => "Export completed",
        ActivityType.ExportFailed => "Export failed",
        ActivityType.AutomationNotification => "Automation notification",
        _ => activityType.ToString(),
    };

    public IReadOnlyList<PreferenceDefinitionGroup> GetGroups()
    {
        return Groups
            .OrderBy(group => group.Order)
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new PreferenceDefinitionGroup
            {
                Key = group.Key,
                Label = group.Label,
                Order = group.Order,
                Preferences = Definitions
                    .Where(definition => definition.GroupKey == group.Key)
                    .OrderBy(definition => definition.Order)
                    .ThenBy(definition => definition.Key, StringComparer.Ordinal)
                    .ToList(),
            })
            .Where(group => group.Preferences.Count > 0)
            .ToList();
    }

    public PreferenceDefinition? Find(string key)
    {
        return Definitions.FirstOrDefault(definition =>
            string.Equals(definition.Key, key, StringComparison.Ordinal));
    }
}
