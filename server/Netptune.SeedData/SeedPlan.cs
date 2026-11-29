using Netptune.SeedData.Seeders;

using static Netptune.SeedData.SeedStep;

namespace Netptune.SeedData;

// The one place seeding order is decided. Seeders read what earlier steps left in SeedContext, and a save point
// is where the rows added so far get their ids, so a seeder that needs another's ids sits after a save point
// that follows it. The order within a stretch matters too wherever the comments say so.
public static class SeedPlan
{
    public static IReadOnlyList<SeedStep> InTransaction { get; } =
    [
        Seed<UserSeeder>(),
        Seed<WorkspaceSeeder>(),
        Seed<WorkspaceUserSeeder>(),
        Seed<StatusSeeder>(),
        Seed<RelationTypeSeeder>(),
        Seed<ProjectSeeder>(),
        Seed<ProjectUserSeeder>(),
        Seed<BoardSeeder>(),
        Seed<BoardGroupSeeder>(),
        Seed<TaskSeeder>(),
        Seed<SprintSeeder>(),
        SeedWithStorage<ProfilePictureSeeder>(),
        SeedWithStorage<WorkspaceFileSeeder>(),
        SavePoint,

        Seed<BoardGroupTaskSeeder>(),
        Seed<TaskAssigneeSeeder>(),
        // Reads the assignees and backdates task.CreatedAt, which the comments and uploads after it date from.
        Seed<EventRecordSeeder>(),
        Seed<SprintReportingSeeder>(),
        Seed<CommentSeeder>(),
        Seed<CommentMentionSeeder>(),
        Seed<ReactionSeeder>(),
        Seed<TaskRelationSeeder>(),
        Seed<TagSeeder>(),
        Seed<TaskTagSeeder>(),
        // Picks tasks by their tags, so it follows TaskTagSeeder.
        Seed<AdditionalBoardSeeder>(),
        SeedWithStorage<WorkspaceFileUploadSeeder>(),
        SavePoint,

        Seed<CommentEventSeeder>(),
        Seed<TaskPinSeeder>(),
        Seed<NotificationSubscriptionSeeder>(),
        Seed<TaskViewSeeder>(),
        Seed<PageSeeder>(),
        Seed<PageVisitSeeder>(),
        // Grants the bots what AutomationRuleSeeder's rules need, and the rules run as those bots.
        Seed<ServiceAccountSeeder>(),
        Seed<AutomationRuleSeeder>(),
        Seed<WorkspaceInviteSeeder>(),
        Seed<ExportDefinitionSeeder>(),
        SavePoint,

        // Archives pages after linking them, and PageEventSeeder records those archives.
        Seed<PageLinkSeeder>(),
        Seed<PageEventSeeder>(),
        Seed<CommandPaletteRecentItemSeeder>(),
        Seed<UserPreferenceSeeder>(),
        Seed<AutomationRunSeeder>(),
        SavePoint,

        Seed<AutomationEffectSeeder>(),
        SavePoint,

        // Every seeder above only collects its events in SeedContext; they are all written here, after which
        // nothing may add another. Notifications point at events, so none reach the DataContext before this.
        Seed<EventLedgerSeeder>(),
        SavePoint,

        Seed<EventActivitySeeder>(),
        SavePoint,

        // A merged entry's notifications carry its id.
        Seed<NotificationSeeder>(),
        SavePoint,

        // After the last save point, which would stamp the tasks and pages again.
        Seed<TaskUpdatedAtSeeder>(),
        Seed<ArchivedPageUpdatedAtSeeder>(),
    ];

    // The exporter reads through its own connection, so it only sees the seeded rows once they are committed.
    public static IReadOnlyList<SeedStep> AfterCommit { get; } =
    [
        SeedWithStorage<ExportJobSeeder>(),
        SavePoint,
    ];

    public static IEnumerable<SeedStep> AllSteps => InTransaction.Concat(AfterCommit);
}
