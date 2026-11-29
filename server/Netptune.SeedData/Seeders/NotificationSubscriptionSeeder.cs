using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class NotificationSubscriptionSeeder : ISeeder
{
    private sealed record SubscriptionTarget(Workspace Workspace, NotificationScope Scope, int ScopeEntityId);

    private static readonly NotificationSubscriptionEvents[] OtherUserEvents =
    [
        NotificationSubscriptionEvents.All,
        NotificationSubscriptionEvents.TaskCreated,
        NotificationSubscriptionEvents.TaskAdded | NotificationSubscriptionEvents.TaskRemoved,
        NotificationSubscriptionEvents.TaskUpdated,
        NotificationSubscriptionEvents.TaskCreated | NotificationSubscriptionEvents.TaskUpdated,
    ];

    private static readonly NotificationScope[] OtherUserScopes =
    [
        NotificationScope.Project,
        NotificationScope.Board,
        NotificationScope.BoardGroup,
        NotificationScope.Sprint,
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var loginUser = context.Users[0];
        var platformApi = context.ProjectByKey("PAT");
        var mobileApp = context.ProjectByKey("MOB");
        var subscribedAt = context.Now.AddDays(-20);

        var mobileBoard = context.DefaultBoardOf(mobileApp);
        var platformSprint = context.ActiveSprintOf(platformApi);
        var projectTarget = new SubscriptionTarget(platformApi.Workspace!, NotificationScope.Project, platformApi.Id);
        var boardTarget = new SubscriptionTarget(mobileApp.Workspace!, NotificationScope.Board, mobileBoard.Id);
        var sprintTarget = new SubscriptionTarget(platformApi.Workspace!, NotificationScope.Sprint, platformSprint.Id);
        var boardEvents = NotificationSubscriptionEvents.TaskCreated | NotificationSubscriptionEvents.TaskAdded;

        AddSubscription(context, loginUser, projectTarget, NotificationSubscriptionEvents.All, subscribedAt);
        AddSubscription(context, loginUser, boardTarget, boardEvents, subscribedAt.AddDays(1));
        AddSubscription(context, loginUser, sprintTarget, NotificationSubscriptionEvents.All, subscribedAt.AddDays(2));

        var otherUsers = context.Users.Skip(1).ToList();

        foreach (var (user, index) in otherUsers.Select((user, index) => (user, index)))
        {
            var target = TargetFor(context, user, index);
            var events = OtherUserEvents[index % OtherUserEvents.Length];

            AddSubscription(context, user, target, events, subscribedAt.AddDays(3 + index));
        }

        await dbContext.NotificationSubscriptions.AddRangeAsync(context.NotificationSubscriptions, ct);
    }

    private static SubscriptionTarget TargetFor(SeedContext context, AppUser user, int index)
    {
        var workspace = context.Workspaces
            .Skip(index % context.Workspaces.Count)
            .Concat(context.Workspaces)
            .First(workspace => context.ContributorsFor(workspace).Contains(user));
        var projects = context.Projects.Where(project => project.Workspace == workspace).ToList();
        var project = projects[index % projects.Count];
        var board = context.DefaultBoardOf(project);
        var firstWorkingGroup = context.BoardGroups.First(group => group.Board == board && group.SortOrder == 1);
        var scope = OtherUserScopes[index % OtherUserScopes.Length];
        var scopeEntityId = scope switch
        {
            NotificationScope.Project => project.Id,
            NotificationScope.Board => board.Id,
            NotificationScope.BoardGroup => firstWorkingGroup.Id,
            _ => context.ActiveSprintOf(project).Id,
        };

        return new SubscriptionTarget(workspace, scope, scopeEntityId);
    }

    private static void AddSubscription(
        SeedContext context,
        AppUser user,
        SubscriptionTarget target,
        NotificationSubscriptionEvents events,
        DateTime createdAt)
    {
        context.NotificationSubscriptions.Add(new NotificationSubscription
        {
            UserId = user.Id,
            Scope = target.Scope,
            ScopeEntityId = target.ScopeEntityId,
            Events = events,
            WorkspaceId = target.Workspace.Id,
            CreatedByUserId = user.Id,
            OwnerId = user.Id,
            CreatedAt = createdAt,
        });
    }
}
