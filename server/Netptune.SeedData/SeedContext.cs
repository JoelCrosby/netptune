using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.SeedData.Automations;
using Netptune.SeedData.Files;
using Netptune.SeedData.Pages;
using Netptune.Transfer.Entities;

namespace Netptune.SeedData;

public sealed class SeedContext
{
    public SeedContext(DateTime now)
    {
        Now = now;
    }

    public DateTime Now { get; }

    public List<AppUser> Users { get; } = [];
    public List<Workspace> Workspaces { get; } = [];
    public List<WorkspaceAppUser> WorkspaceUsers { get; } = [];
    public List<Project> Projects { get; } = [];
    public List<ProjectUser> ProjectUsers { get; } = [];
    public List<Sprint> Sprints { get; } = [];
    public List<Board> Boards { get; } = [];
    public List<BoardGroup> BoardGroups { get; } = [];
    public List<ProjectTaskInBoardGroup> TaskBoardGroups { get; } = [];
    public List<Status> Statuses { get; } = [];
    public List<RelationType> RelationTypes { get; } = [];
    public List<ProjectTask> Tasks { get; } = [];
    public List<ProjectTaskAppUser> TaskAssignees { get; } = [];
    public List<EventRecord> EventRecords { get; } = [];
    public List<EventStreamHead> EventStreamHeads { get; } = [];
    public List<ActivityEntry> ActivityEntries { get; } = [];
    public List<Comment> Comments { get; } = [];
    public List<Tag> Tags { get; } = [];
    public List<ProjectTaskTag> TaskTags { get; } = [];
    public List<Notification> Notifications { get; } = [];
    public List<ProjectTaskRelation> TaskRelations { get; } = [];
    public List<CommentMention> CommentMentions { get; } = [];
    public List<Reaction> Reactions { get; } = [];
    public List<TaskPin> TaskPins { get; } = [];
    public List<NotificationSubscription> NotificationSubscriptions { get; } = [];
    public List<TaskView> TaskViews { get; } = [];
    public List<UserPreferenceValue> UserPreferences { get; } = [];
    public List<CommandPaletteRecentItem> CommandPaletteRecentItems { get; } = [];
    public List<Page> Pages { get; } = [];
    public List<PageVersion> PageVersions { get; } = [];
    public List<PageLink> PageLinks { get; } = [];
    public List<PageTag> PageTags { get; } = [];
    public List<PageFavourite> PageFavourites { get; } = [];
    public List<PageVisit> PageVisits { get; } = [];
    public List<AppUser> ServiceAccountUsers { get; } = [];
    public List<ServiceAccount> ServiceAccounts { get; } = [];
    public List<WorkspaceAppUser> ServiceAccountMembers { get; } = [];
    public List<ServiceAccountOwner> ServiceAccountOwners { get; } = [];
    public List<ApiCredential> ApiCredentials { get; } = [];
    public List<AutomationRule> AutomationRules { get; } = [];
    public List<AutomationRun> AutomationRuns { get; } = [];
    public List<Flag> Flags { get; } = [];
    public List<ScheduledAutomationAction> ScheduledAutomationActions { get; } = [];
    public List<AutomationOutcome> AutomationOutcomes { get; } = [];
    public List<WorkspaceInvite> WorkspaceInvites { get; } = [];
    public List<ExportDefinition> ExportDefinitions { get; } = [];
    public List<WorkspaceFile> WorkspaceFiles { get; } = [];
    public List<TaskFile> TaskFiles { get; } = [];
    public List<ExportJob> ExportJobs { get; } = [];

    public Dictionary<WorkspaceFile, SeedFileSource> FileSources { get; } = new(ReferenceEqualityComparer.Instance);

    public Dictionary<string, WorkspaceFile> InlineImages { get; } = [];

    public Dictionary<Page, PageSeed> PageSeeds { get; } = new(ReferenceEqualityComparer.Instance);

    // Joined an Active sprint after it started, so they are outside its commitment and enter through a
    // scope.member-changed "added" event instead. Compared by reference because entity records hash their
    // mutable values.
    public HashSet<ProjectTask> TasksAddedAfterSprintStart { get; } = new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<string, int> EventCountsByStream = [];

    // Named by the event's place in its subject's stream, so the same seed hands out the same ids every run.
    public Guid NextEventId(string stream)
    {
        var ordinal = EventCountsByStream.GetValueOrDefault(stream) + 1;

        EventCountsByStream[stream] = ordinal;

        return SeedGuids.Stable($"event/{stream}/{ordinal}");
    }

    public List<AppUser> UsersFor(Workspace workspace)
    {
        return WorkspaceUsers.Where(wu => wu.Workspace == workspace).Select(wu => wu.User).ToList();
    }

    public List<AppUser> ContributorsFor(Workspace workspace)
    {
        return WorkspaceUsers
            .Where(wu => wu.Workspace == workspace && wu.Role != WorkspaceRole.Viewer)
            .Select(wu => wu.User)
            .ToList();
    }

    public AppUser MemberWithRole(Workspace workspace, WorkspaceRole role)
    {
        return WorkspaceUsers.First(member => member.Workspace == workspace && member.Role == role).User;
    }

    public Workspace WorkspaceBySlug(string slug) => Workspaces.Single(workspace => workspace.Slug == slug);

    public Project ProjectByKey(string key) => Projects.Single(project => project.Key == key);

    public ProjectTask TaskByKey(string projectKey, int scopeId)
    {
        return Tasks.Single(task => task.Project!.Key == projectKey && task.ProjectScopeId == scopeId);
    }

    public Sprint ActiveSprintOf(Project project)
    {
        return Sprints.Single(sprint => sprint.Project == project && sprint.Status == SprintStatus.Active);
    }

    public Board DefaultBoardOf(Project project) => Boards.First(board => board.Project == project);

    public ProjectTask TaskBySystemId(Workspace workspace, string systemId)
    {
        var separator = systemId.LastIndexOf('-');
        var projectKey = systemId[..separator];
        var scopeId = int.Parse(systemId[(separator + 1)..]);
        var task = TaskByKey(projectKey, scopeId);

        if (task.Workspace != workspace)
        {
            throw new InvalidOperationException($"Task {systemId} is not in workspace {workspace.Slug}.");
        }

        return task;
    }

    public AppUser MemberByFirstname(Workspace workspace, string firstname)
    {
        return UsersFor(workspace).Single(user => string.Equals(user.Firstname, firstname, StringComparison.OrdinalIgnoreCase));
    }

    public Page PageByKey(string key) => PageSeeds.Single(pair => pair.Value.Key == key).Key;

    public ServiceAccount ServiceAccountNamed(Workspace workspace, string name)
    {
        return ServiceAccounts.Single(account => account.Workspace == workspace && account.User.Firstname == name);
    }

    public WorkspaceAppUser MembershipOf(ServiceAccount account)
    {
        return ServiceAccountMembers.Single(member => member.User == account.User);
    }

    public AutomationRule AutomationRuleNamed(string name) => AutomationRules.Single(rule => rule.Name == name);

    public Status StatusByKey(Workspace workspace, string key)
    {
        return Statuses.Single(status => status.Workspace == workspace && status.Key == key);
    }
}
