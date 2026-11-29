using System.Globalization;

using Netptune.Core.Entities;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

// Urls match what the palette records: search results carry the server's result url, and places carry the
// client route plus the section fragment.
public sealed class CommandPaletteRecentItemSeeder : ISeeder
{
    private sealed record RecentSeed
    {
        public required string Type { get; init; }

        public string? EntityId { get; init; }

        public required string Title { get; init; }

        public required string Path { get; init; }
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var loginUser = context.Users[0];
        var acme = context.WorkspaceBySlug("acme-corp");
        var platformApi = context.ProjectByKey("PAT");
        var mobileBoard = context.DefaultBoardOf(context.ProjectByKey("MOB"));
        var activeSprint = context.ActiveSprintOf(platformApi);
        var incidentResponse = context.PageByKey("acme/runbooks/incident-response");
        var now = context.Now;

        List<RecentSeed> seeds =
        [
            TaskRecent(context.TaskByKey("PAT", 14)),
            TaskRecent(context.TaskByKey("MOB", 16)),
            new RecentSeed
            {
                Type = "sprint",
                EntityId = Id(activeSprint.Id),
                Title = activeSprint.Name,
                Path = $"sprints/{activeSprint.Identifier}",
            },
            new RecentSeed
            {
                Type = "place",
                Title = "Reports › Workload",
                Path = "reports#workload",
            },
            new RecentSeed
            {
                Type = "page",
                EntityId = Id(incidentResponse.Id),
                Title = incidentResponse.Title,
                Path = $"pages/{incidentResponse.Slug}",
            },
            new RecentSeed
            {
                Type = "project",
                EntityId = Id(platformApi.Id),
                Title = platformApi.Name,
                Path = $"projects/{platformApi.Id}",
            },
            TaskRecent(context.TaskByKey("PAT", 10)),
            new RecentSeed
            {
                Type = "board",
                EntityId = Id(mobileBoard.Id),
                Title = mobileBoard.Name,
                Path = $"boards/{mobileBoard.Identifier}",
            },
            new RecentSeed
            {
                Type = "place",
                Title = "Workspace settings › Tag Settings",
                Path = "settings/workspace/tags",
            },
        ];

        var recentItems = seeds.Select((seed, index) => new CommandPaletteRecentItem
        {
            UserId = loginUser.Id,
            WorkspaceId = acme.Id,
            Type = seed.Type,
            EntityId = seed.EntityId,
            Title = seed.Title,
            Url = $"/{acme.Slug}/{seed.Path}",
            LastAccessedAt = now.AddMinutes(-35 - index * 190),
        });

        context.CommandPaletteRecentItems.AddRange(recentItems);

        await dbContext.CommandPaletteRecentItems.AddRangeAsync(context.CommandPaletteRecentItems, ct);
    }

    private static RecentSeed TaskRecent(ProjectTask task)
    {
        var systemId = $"{task.Project!.Key}-{task.ProjectScopeId}";

        return new RecentSeed
        {
            Type = "task",
            EntityId = Id(task.Id),
            Title = task.Name,
            Path = $"tasks/{systemId}",
        };
    }

    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
}
