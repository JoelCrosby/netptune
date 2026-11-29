using Netptune.Core.Entities;
using Netptune.Core.Models.Pages;
using Netptune.Data.Contexts;
using Netptune.SeedData.Pages;

namespace Netptune.SeedData.Seeders;

// Resolving the page placeholders is an edit, so it adds a revision. Saving the edit stamps UpdatedAt with the
// seed run's time, which is why the review targets carry no page placeholders. Links are built before the
// archived page is archived, as they would have been when it was still live, which leaves a broken link
// behind for the review list.
public sealed class PageLinkSeeder : ISeeder
{
    private static readonly TimeSpan EditSpacing = TimeSpan.FromMinutes(25);

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var now = context.Now;
        var pagesWithPlaceholders = context.Pages.Where(page => SeedPageText.HasPageTokens(page.Body)).ToList();
        var editedAt = now.AddMinutes(-15);
        var resolvedVersions = new List<PageVersion>();

        foreach (var page in pagesWithPlaceholders)
        {
            var version = ResolvePlaceholders(context, page, editedAt);

            context.PageVersions.Add(version);
            resolvedVersions.Add(version);

            editedAt -= EditSpacing;
        }

        await dbContext.PageVersions.AddRangeAsync(resolvedVersions, ct);

        foreach (var workspace in context.Workspaces)
        {
            var sources = context.Pages
                .Where(page => page.Workspace == workspace && page.Body is not null)
                .Select(page => new PageLinkSource(page.Id, page.Body))
                .ToList();
            var links = await SeedPageLinks.Build(context, workspace, sources, ct);

            context.PageLinks.AddRange(links);
        }

        await dbContext.PageLinks.AddRangeAsync(context.PageLinks, ct);

        var archivedAt = ArchivedAt(context);
        var pagesToArchive = context.Pages.Where(page => context.PageSeeds[page].ArchivedAfterLinking);

        foreach (var page in pagesToArchive)
        {
            page.Delete(page.CreatedByUserId!);
            page.UpdatedAt = archivedAt;
        }
    }

    public static DateTime ArchivedAt(SeedContext context) => context.Now.AddMinutes(-5);

    private static PageVersion ResolvePlaceholders(SeedContext context, Page page, DateTime editedAt)
    {
        var editor = NextEditor(context, page);
        var body = SeedPageText.ResolvePageTokens(page.Body!, context.PageByKey);

        page.Body = body;
        page.Revision += 1;
        page.ModifiedByUserId = editor.Id;

        var snapshot = new PageVersionSnapshot
        {
            PageId = page.Id,
            Revision = page.Revision,
            Title = page.Title,
            Body = body,
            UserId = editor.Id,
        };

        return snapshot.ToVersion(editedAt);
    }

    private static AppUser NextEditor(SeedContext context, Page page)
    {
        var contributors = context.ContributorsFor(page.Workspace!);
        var latestVersion = context.PageVersions.Where(version => version.PageId == page.Id).MaxBy(version => version.Revision)!;
        var lastEditorIndex = contributors.FindIndex(user => user.Id == latestVersion.CreatedByUserId);

        return contributors[(lastEditorIndex + 1) % contributors.Count];
    }
}
