using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Models.Pages;
using Netptune.Data.Contexts;
using Netptune.SeedData.Pages;

namespace Netptune.SeedData.Seeders;

// {{page:…}} placeholders stay in the body for PageLinkSeeder, so the versions written here read the linked
// pages as plain titles.
public sealed class PageSeeder : ISeeder
{
    private sealed record PageRevision
    {
        public int Revision { get; init; }

        public string? Body { get; init; }

        public DateTime CreatedAt { get; init; }

        public required AppUser Author { get; init; }
    }

    private sealed record PagePosition(Workspace Workspace, int SeedIndex);

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var now = context.Now;
        var seeds = SeedPageContent.Build(context);
        var titlesByKey = seeds.ToDictionary(seed => seed.Key, seed => seed.Title);

        foreach (var seed in seeds)
        {
            var workspace = context.WorkspaceBySlug(seed.WorkspaceSlug);
            var seedIndex = context.PageSeeds.Values.Count(other => other.WorkspaceSlug == seed.WorkspaceSlug);
            var position = new PagePosition(workspace, seedIndex);
            var page = BuildPage(context, seed, position, now);
            var revisions = RevisionsOf(context, page, seed, position, titlesByKey);

            context.Pages.Add(page);
            context.PageSeeds[page] = seed;
            context.PageVersions.AddRange(revisions.Select(revision => ToVersion(page, revision)));
            context.PageTags.AddRange(TagsOf(context, page, seed));
        }

        await dbContext.Pages.AddRangeAsync(context.Pages, ct);
        await dbContext.PageVersions.AddRangeAsync(context.PageVersions, ct);
        await dbContext.PageTags.AddRangeAsync(context.PageTags, ct);
    }

    private static Page BuildPage(SeedContext context, PageSeed seed, PagePosition position, DateTime now)
    {
        var workspace = position.Workspace;
        var parent = seed.ParentKey is null ? null : context.PageByKey(seed.ParentKey);
        var project = parent is null ? ProjectFor(context, seed) : parent.Project;
        var siblingCount = context.Pages.Count(page => page.Workspace == workspace && page.Parent == parent);
        var body = seed.Body is null ? null : SeedPageText.ResolveEntityTokens(seed.Body, workspace, context);
        var createdAt = now.AddDays(-seed.CreatedDaysAgo).AddHours(-(siblingCount % 5));
        var hasEdits = seed.ExtraRevisions > 0;
        var lastEditedAt = hasEdits ? now.AddDays(-seed.UpdatedDaysAgo).AddHours(-2) : createdAt;
        var reviewedAt = seed.ReviewedDaysAgo is { } reviewedDaysAgo ? now.AddDays(-reviewedDaysAgo) : (DateTime?)null;
        var reviewer = reviewedAt.HasValue ? context.MemberWithRole(workspace, WorkspaceRole.Admin) : null;
        var creator = AuthorFor(context, position, 0);
        var lastEditor = AuthorFor(context, position, seed.ExtraRevisions);

        return new Page
        {
            Kind = seed.Kind,
            Parent = parent,
            Project = project,
            Title = seed.Title,
            Slug = PageSlug.Create(seed.Title, body),
            Body = body,
            Icon = seed.Icon,
            SortOrder = siblingCount + 1,
            Status = seed.Status,
            Revision = 1 + seed.ExtraRevisions,
            ReviewedAt = reviewedAt,
            ReviewedByUser = reviewer,
            Workspace = workspace,
            CreatedAt = createdAt,
            UpdatedAt = lastEditedAt,
            CreatedByUser = creator,
            Owner = creator,
            ModifiedByUser = lastEditor,
        };
    }

    private static Project? ProjectFor(SeedContext context, PageSeed seed)
    {
        return seed.ProjectKey is null ? null : context.ProjectByKey(seed.ProjectKey);
    }

    // Authors rotate through the contributors, so neighbouring versions never share an author and the app's
    // same-author coalescing would not have merged them.
    private static AppUser AuthorFor(SeedContext context, PagePosition position, int revisionOffset)
    {
        var contributors = context.ContributorsFor(position.Workspace);

        return contributors[(position.SeedIndex + revisionOffset) % contributors.Count];
    }

    private static List<PageRevision> RevisionsOf(
        SeedContext context,
        Page page,
        PageSeed seed,
        PagePosition position,
        Dictionary<string, string> titlesByKey)
    {
        var bodyWithoutLinks = page.Body is null ? null : SeedPageText.WithoutPageTokens(page.Body, key => titlesByKey[key]);
        var sectionCount = bodyWithoutLinks is null ? 0 : SeedPageText.Sections(bodyWithoutLinks).Count;
        var hasEdits = seed.ExtraRevisions > 0;
        var lacksSectionPerEdit = hasEdits && sectionCount <= seed.ExtraRevisions;
        var editSpan = page.UpdatedAt!.Value - page.CreatedAt;

        if (lacksSectionPerEdit)
        {
            throw new InvalidOperationException($"Page {seed.Key} needs more sections than its {seed.ExtraRevisions} extra revisions.");
        }

        return Enumerable.Range(0, seed.ExtraRevisions + 1)
            .Select(offset =>
            {
                var isLatest = offset == seed.ExtraRevisions;
                var keptSections = sectionCount - seed.ExtraRevisions + offset;
                var body = isLatest || bodyWithoutLinks is null
                    ? bodyWithoutLinks
                    : SeedPageText.FirstSections(bodyWithoutLinks, keptSections);
                var createdAt = isLatest ? page.UpdatedAt.Value : page.CreatedAt + editSpan * offset / seed.ExtraRevisions;
                var author = AuthorFor(context, position, offset);

                return new PageRevision
                {
                    Revision = offset + 1,
                    Body = body,
                    CreatedAt = createdAt,
                    Author = author,
                };
            })
            .ToList();
    }

    private static PageVersion ToVersion(Page page, PageRevision revision)
    {
        var snapshot = new PageVersionSnapshot
        {
            Revision = revision.Revision,
            Title = page.Title,
            Body = revision.Body,
            UserId = revision.Author.Id,
        };
        var version = snapshot.ToVersion(revision.CreatedAt);

        version.Page = page;

        return version;
    }

    private static IEnumerable<PageTag> TagsOf(SeedContext context, Page page, PageSeed seed)
    {
        return seed.Tags.Select(name => new PageTag
        {
            Page = page,
            Tag = context.Tags.Single(tag => tag.Workspace == page.Workspace && tag.Name == name),
        });
    }
}
