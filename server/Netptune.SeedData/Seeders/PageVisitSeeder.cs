using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Pages;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class PageVisitSeeder : ISeeder
{
    private const int VisitPercent = 55;

    private static readonly string[] LoginUserFavouriteKeys =
    [
        "acme/handbook/onboarding",
        "acme/runbooks/incident-response",
        "acme/projects/platform-api",
        "oss/guides/contributing",
        "ops/cluster-architecture",
    ];

    private static readonly (string Firstname, string PageKey)[] MemberFavourites =
    [
        ("alice", "acme/runbooks/incident-response"),
        ("ben", "acme/decisions/adr-002"),
        ("clara", "acme/projects/mobile-release"),
        ("emma", "hub/metrics"),
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var random = new Random(42);
        var now = context.Now;
        var documents = context.Pages.Where(page => page.Kind == PageKind.Document).ToList();

        foreach (var page in documents)
        {
            context.PageVisits.AddRange(VisitsOf(context, page, random, now));
        }

        context.PageFavourites.AddRange(LoginUserFavourites(context));
        context.PageFavourites.AddRange(MemberFavourites.Select(favourite => FavouriteOf(context, favourite)));

        await dbContext.PageVisits.AddRangeAsync(context.PageVisits, ct);
        await dbContext.PageFavourites.AddRangeAsync(context.PageFavourites, ct);
    }

    private static List<PageVisit> VisitsOf(SeedContext context, Page page, Random random, DateTime now)
    {
        var reviewTarget = context.PageSeeds[page].ReviewTarget;

        return reviewTarget switch
        {
            PageReviewReason.Stale => [],
            PageReviewReason.Unvisited => [OldVisit(page, now)],
            _ => RecentVisits(context, page, random, now),
        };
    }

    private static PageVisit OldVisit(Page page, DateTime now)
    {
        var visitedAt = now.AddDays(-(PageReviewWindow.UnvisitedAfterDays + 10));

        return new PageVisit
        {
            Page = page,
            UserId = page.CreatedByUser!.Id,
            VisitedAt = visitedAt,
        };
    }

    private static List<PageVisit> RecentVisits(SeedContext context, Page page, Random random, DateTime now)
    {
        var loginUser = context.Users[0];
        var members = context.UsersFor(page.Workspace!);
        var visitors = members
            .Where(user => user == loginUser || random.Next(100) < VisitPercent)
            .ToList();

        return visitors.Select(user =>
        {
            var daysSinceCreated = Math.Max(1, (int)(now - page.CreatedAt).TotalDays);
            var daysAgo = random.Next(0, Math.Min(daysSinceCreated, 30));
            var visitedAt = now.AddDays(-daysAgo).AddMinutes(-random.Next(30, 600));

            return new PageVisit
            {
                Page = page,
                UserId = user.Id,
                VisitedAt = visitedAt,
            };
        }).ToList();
    }

    private static IEnumerable<PageFavourite> LoginUserFavourites(SeedContext context)
    {
        var loginUser = context.Users[0];

        return LoginUserFavouriteKeys.Select((key, index) => new PageFavourite
        {
            Page = context.PageByKey(key),
            UserId = loginUser.Id,
            SortOrder = index,
        });
    }

    private static PageFavourite FavouriteOf(SeedContext context, (string Firstname, string PageKey) favourite)
    {
        var page = context.PageByKey(favourite.PageKey);
        var user = context.MemberByFirstname(page.Workspace!, favourite.Firstname);

        return new PageFavourite
        {
            Page = page,
            UserId = user.Id,
            SortOrder = 0,
        };
    }
}
