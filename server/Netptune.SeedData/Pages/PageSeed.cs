using Netptune.Core.Enums;

namespace Netptune.SeedData.Pages;

// Bodies hold {{task:KEY-N}}, {{done:KEY-N}} and {{user:firstname}} placeholders, resolved when the page is
// added, and {{page:key}} placeholders, resolved once every page has an id. {{image:key}} places an image
// WorkspaceFileSeeder uploaded, and is dropped when file seeding is off.
public sealed record PageSeed
{
    public required string WorkspaceSlug { get; init; }

    public required string Key { get; init; }

    public required string Title { get; init; }

    public PageKind Kind { get; init; } = PageKind.Document;

    public string? ParentKey { get; init; }

    public string? ProjectKey { get; init; }

    public PageStatus Status { get; init; } = PageStatus.Published;

    public string? Icon { get; init; }

    public string? Body { get; init; }

    public string[] Tags { get; init; } = [];

    public int CreatedDaysAgo { get; init; }

    public int UpdatedDaysAgo { get; init; }

    // Each extra revision adds the next "## " section, so earlier versions read as the page being written.
    public int ExtraRevisions { get; init; }

    public int? ReviewedDaysAgo { get; init; }

    public PageReviewReason? ReviewTarget { get; init; }

    public bool ArchivedAfterLinking { get; init; }
}
