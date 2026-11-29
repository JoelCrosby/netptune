using FluentAssertions;

using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Models.Pages;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public sealed partial class SeedDataTests
{
    private sealed record ExpectedLink
    {
        public int PageId { get; init; }

        public PageLinkTargetType TargetType { get; init; }

        public required string TargetId { get; init; }

        public string? Snippet { get; init; }
    }

    [Fact]
    public void Pages_ShouldGiveFoldersNoBodyAndChildrenTheirParentsProject()
    {
        var folders = Context.Pages.Where(page => page.Kind == PageKind.Folder).ToList();
        var documents = Context.Pages.Where(page => page.Kind == PageKind.Document).ToList();
        var children = Context.Pages.Where(page => page.Parent is not null).ToList();

        folders.Should().NotBeEmpty().And.OnlyContain(page => page.Body == null && page.Status == PageStatus.Draft);
        documents.Should().OnlyContain(page => !string.IsNullOrWhiteSpace(page.Body) && !PageBody.IsTooLarge(page.Body));
        children.Should().OnlyContain(page => page.ProjectId == page.Parent!.ProjectId && page.WorkspaceId == page.Parent.WorkspaceId);
        Context.Pages.Should().OnlyContain(page => !page.IsTemplate);
        Context.Pages.Should().OnlyContain(page => page.Title.Length <= PageTitle.MaxLength);
        Context.Pages.Should().OnlyContain(page => page.Icon == null || page.Icon.Length <= 64);
    }

    [Fact]
    public void Pages_ShouldHaveUniqueSlugsAndSortOrdersCountingUpWithinEachParent()
    {
        var slugsPerWorkspace = Context.Pages.GroupBy(page => page.WorkspaceId);
        var siblingGroups = Context.Pages.GroupBy(page => (page.WorkspaceId, page.ParentId));

        slugsPerWorkspace.Should().OnlyContain(group => group.Select(page => page.Slug).Distinct().Count() == group.Count());
        Context.Pages.Should().OnlyContain(page => PageSlug.IdOf(page.Slug) != null && page.Slug.Length <= PageTree.SlugMaxLength);

        foreach (var siblings in siblingGroups)
        {
            var sortOrders = siblings.Select(page => page.SortOrder).Order();
            var expected = Enumerable.Range(1, siblings.Count()).Select(index => (double)index);

            sortOrders.Should().Equal(expected);
        }
    }

    [Fact]
    public void Pages_ShouldFollowThePlannedTreeAndMixOfDrafts()
    {
        var acme = Context.WorkspaceBySlug("acme-corp");
        var acmePages = Context.Pages.Where(page => page.Workspace == acme).ToList();
        var acmeFolders = acmePages.Where(page => page.Kind == PageKind.Folder).Select(page => page.Title);
        var documents = Context.Pages.Where(page => page.Kind == PageKind.Document).ToList();
        var draftShare = documents.Count(page => page.Status == PageStatus.Draft) / (double)documents.Count;
        var otherWorkspaces = Context.Workspaces.Where(workspace => workspace != acme);

        acmeFolders.Should().BeEquivalentTo("Engineering handbook", "Runbooks", "Decisions", "Release notes");
        acmePages.Should().Contain(page => page.Parent == null && page.Project != null && page.Project.Key == "PAT");
        acmePages.Should().Contain(page => page.Parent == null && page.Project != null && page.Project.Key == "MOB");
        acmePages.Should().Contain(page => page.Parent != null && page.Parent.Project != null && page.Parent.Parent == null);
        acmePages.Should().Contain(page => page.Parent == null && page.Project == null && page.Kind == PageKind.Document);
        draftShare.Should().BeInRange(0.2, 0.4);

        foreach (var workspace in otherWorkspaces)
        {
            Context.Pages.Count(page => page.Workspace == workspace).Should().BeInRange(4, 6);
        }
    }

    [Fact]
    public void ReleaseNotes_ShouldKeepTheTemplateShape()
    {
        var releaseNotes = Context.Pages.Where(page => page.Title.StartsWith("Release notes: ")).ToList();

        releaseNotes.Should().HaveCount(2);

        foreach (var page in releaseNotes)
        {
            var sprintName = page.Title["Release notes: ".Length..];
            var firstVersion = Context.PageVersions.Single(version => version.PageId == page.Id && version.Revision == 1);
            var completed = Context.Tasks
                .Where(task => task.Sprint?.Name == sprintName && task.Status!.Category == StatusCategory.Done)
                .OrderBy(task => task.ProjectScopeId)
                .Select(task => new ReleaseNoteTask($"{task.Project!.Key}-{task.ProjectScopeId}", task.Name))
                .ToList();

            completed.Should().NotBeEmpty();
            firstVersion.Body.Should().Be(PageTemplates.ReleaseNotes(sprintName, completed));
        }
    }

    [Fact]
    public void Pages_ShouldResolveEveryPlaceholderInBodiesAndVersions()
    {
        var bodies = Context.Pages
            .Select(page => page.Body)
            .Concat(Context.PageVersions.Select(version => version.Body))
            .OfType<string>()
            .ToList();

        bodies.Should().NotBeEmpty().And.OnlyContain(body => !body.Contains("{{") && !body.Contains("}}"));
    }

    [Fact]
    public void PageVersions_ShouldRunFromRevisionOneToThePagesRevision()
    {
        foreach (var page in Context.Pages)
        {
            var versions = Context.PageVersions
                .Where(version => version.PageId == page.Id)
                .OrderBy(version => version.Revision)
                .ToList();
            var expectedRevisions = Enumerable.Range(1, page.Revision);

            versions.Select(version => version.Revision).Should().Equal(expectedRevisions);
            versions[0].CreatedAt.Should().Be(page.CreatedAt);
            versions[0].CreatedByUserId.Should().Be(page.CreatedByUserId);
            versions[^1].Body.Should().Be(page.Body);
            versions[^1].Title.Should().Be(page.Title);
            versions.Should().OnlyContain(version => version.CreatedAt <= Context.Now);

            foreach (var (previous, next) in versions.Zip(versions.Skip(1)))
            {
                var wouldCoalesce = PageVersionPolicy.ShouldCoalesce(previous, next.CreatedByUserId, next.CreatedAt);

                wouldCoalesce.Should().BeFalse();
                next.CreatedAt.Should().BeAfter(previous.CreatedAt);
            }
        }
    }

    [Fact]
    public void PageVersions_ShouldGiveSomePagesALongHistoryFromSeveralAuthors()
    {
        var histories = Context.PageVersions
            .GroupBy(version => version.PageId)
            .Where(group => group.Count() >= 3 && group.Select(version => version.CreatedByUserId).Distinct().Count() >= 3);

        histories.Should().HaveCountGreaterThanOrEqualTo(3);
    }

    [Fact]
    public void PageLinks_ShouldMatchTheReferencesInEachFinalBody()
    {
        var expected = Context.Pages
            .Where(page => page.Body is not null)
            .SelectMany(ExpectedLinksOf)
            .ToList();
        var actual = Context.PageLinks
            .Select(link => new ExpectedLink
            {
                PageId = link.PageId,
                TargetType = link.TargetType,
                TargetId = link.TargetId,
                Snippet = link.Snippet,
            })
            .ToList();

        actual.Should().BeEquivalentTo(expected);
        Context.PageLinks.Should().OnlyContain(link => !link.IsExplicit);
        Context.PageLinks.Should().Contain(link => link.TargetType == PageLinkTargetType.Task);
        Context.PageLinks.Should().Contain(link => link.TargetType == PageLinkTargetType.Page);
        Context.PageLinks.Should().NotContain(link => link.Snippet!.Contains("postmortem template"));
    }

    [Fact]
    public void PageReferences_ShouldPointAtMembersAndTasksOfTheSameWorkspace()
    {
        foreach (var page in Context.Pages.Where(page => page.Body is not null))
        {
            var references = PageReferenceParser.Parse(page.Body);
            var memberIds = Context.UsersFor(page.Workspace!).Select(user => user.Id).ToHashSet();
            var userKeys = references.Where(reference => reference.Kind == PageLinkTargetType.User).Select(reference => reference.Key);
            var taskKeys = references.Where(reference => reference.Kind == PageLinkTargetType.Task).Select(reference => reference.Key);
            var pageKeys = references.Where(reference => reference.Kind == PageLinkTargetType.Page).Select(reference => reference.Key);

            var unknownUsers = userKeys.Where(key => !memberIds.Contains(key));
            var unknownTasks = taskKeys.Where(key => FindTask(page.WorkspaceId, key) == null);
            var unknownPages = pageKeys.Where(key => FindPage(page.WorkspaceId, key) == null);

            unknownUsers.Should().BeEmpty();
            unknownTasks.Should().BeEmpty();
            unknownPages.Should().BeEmpty();
        }
    }

    [Fact]
    public void PageTagsFavouritesAndVisits_ShouldRespectTheUniqueIndexes()
    {
        var loginUser = Context.Users[0];
        var acme = Context.WorkspaceBySlug("acme-corp");
        var viewerIds = Context.WorkspaceUsers
            .Where(member => member.Role == WorkspaceRole.Viewer)
            .Select(member => (member.Workspace.Id, member.User.Id))
            .ToHashSet();
        var memberships = Context.WorkspaceUsers.Select(member => (member.Workspace.Id, member.User.Id)).ToHashSet();
        var tagCountsPerDocument = Context.Pages
            .Where(page => page.Kind == PageKind.Document)
            .Select(page => Context.PageTags.Count(pageTag => pageTag.Page == page));
        var loginUserAcmeFavourites = Context.PageFavourites.Count(favourite => favourite.UserId == loginUser.Id && favourite.Page!.Workspace == acme);

        Context.PageTags.Select(pageTag => (pageTag.PageId, pageTag.TagId)).Should().OnlyHaveUniqueItems();
        Context.PageTags.Should().OnlyContain(pageTag => pageTag.Tag!.WorkspaceId == pageTag.Page!.WorkspaceId);
        Context.PageTags.Should().OnlyContain(pageTag => pageTag.Page!.Kind == PageKind.Document);
        tagCountsPerDocument.Should().OnlyContain(count => count >= 1 && count <= 3);
        Context.PageTags.Should().Contain(pageTag => pageTag.Tag!.Name == "Runbook");

        Context.PageFavourites.Select(favourite => (favourite.PageId, favourite.UserId)).Should().OnlyHaveUniqueItems();
        Context.PageFavourites.Should().OnlyContain(favourite => IsMember(memberships, favourite.Page!.WorkspaceId, favourite.UserId));
        loginUserAcmeFavourites.Should().Be(3);

        Context.PageVisits.Select(visit => (visit.PageId, visit.UserId)).Should().OnlyHaveUniqueItems();
        Context.PageVisits.Should().OnlyContain(visit => IsMember(memberships, visit.Page!.WorkspaceId, visit.UserId));
        Context.PageVisits.Should().OnlyContain(visit => visit.VisitedAt >= visit.Page!.CreatedAt && visit.VisitedAt <= Context.Now);
        Context.PageVisits.Should().Contain(visit => IsMember(viewerIds, visit.Page!.WorkspaceId, visit.UserId));
    }

    [Fact]
    public void PageReviewTargets_ShouldBeTheOnlyPagesNeedingReview()
    {
        var now = Context.Now;
        var acme = Context.WorkspaceBySlug("acme-corp");
        var reviewable = Context.Pages
            .Where(page => !page.IsDeleted && page.Kind == PageKind.Document && page.Status == PageStatus.Published)
            .ToList();

        foreach (var page in reviewable)
        {
            var window = PageReviewWindow.At(page.WorkspaceId, now, 50);
            var reason = ReviewReasonOf(page, window);

            reason.Should().Be(Context.PageSeeds[page].ReviewTarget, $"page '{page.Title}' should only need review when it is a target");
        }

        var acmeReasons = reviewable
            .Where(page => page.Workspace == acme)
            .Select(page => ReviewReasonOf(page, PageReviewWindow.At(acme.Id, now, 50)))
            .OfType<PageReviewReason>();

        acmeReasons.Should().BeEquivalentTo([PageReviewReason.BrokenLinks, PageReviewReason.Stale, PageReviewReason.Unvisited]);
        Context.Pages.Count(page => page.ReviewedAt != null && page.ReviewedByUserId != null).Should().BeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public void PageReviewTargets_ShouldNotBeEditedByTheLinkPhase()
    {
        var unvisitedBefore = Context.Now.AddDays(-PageReviewWindow.UnvisitedAfterDays);
        var timedTargets = Context.Pages.Where(page => Context.PageSeeds[page].ReviewTarget is PageReviewReason.Stale or PageReviewReason.Unvisited);

        foreach (var page in timedTargets)
        {
            var latestVersion = Context.PageVersions.Where(version => version.PageId == page.Id).MaxBy(version => version.CreatedAt)!;

            latestVersion.CreatedAt.Should().BeBefore(unvisitedBefore);
            page.UpdatedAt.Should().Be(latestVersion.CreatedAt);
        }
    }

    [Fact]
    public void OpenSource_ShouldBePublicWithPublishedDocumentsAndHiddenDrafts()
    {
        var openSource = Context.WorkspaceBySlug("open-source");
        var pages = Context.Pages.Where(page => page.Workspace == openSource && !page.IsDeleted).ToList();
        var nodes = pages.Select(page => new PageVisibilityNode
        {
            Id = page.Id,
            ParentId = page.ParentId,
            Kind = page.Kind,
            Status = page.Status,
        }).ToList();
        var visibleIds = PublicPageVisibility.VisibleIds(nodes);
        var publishedDocuments = pages.Where(page => page.Kind == PageKind.Document && page.Status == PageStatus.Published).ToList();
        var drafts = pages.Where(page => page.Kind == PageKind.Document && page.Status == PageStatus.Draft).ToList();

        openSource.IsPublic.Should().BeTrue();
        openSource.PublicPermissions.Should().BeNull();
        Context.Workspaces.Where(workspace => workspace != openSource).Should().OnlyContain(workspace => !workspace.IsPublic);
        publishedDocuments.Should().HaveCountGreaterThanOrEqualTo(3).And.OnlyContain(page => visibleIds.Contains(page.Id));
        drafts.Should().NotBeEmpty().And.OnlyContain(page => !visibleIds.Contains(page.Id));
    }

    [Fact]
    public void PageEvents_ShouldRecordEachCreationEditAndArchive()
    {
        foreach (var page in Context.Pages)
        {
            var events = Context.EventRecords
                .Where(record => record.SubjectType == "page" && record.SubjectId == page.Id.ToString())
                .OrderBy(record => record.OccurredAt)
                .ToList();
            var activityTypes = events.Select(record => (ActivityType)record.Payload.RootElement.GetProperty("activityType").GetInt32()).ToList();
            var expectedEdits = Enumerable.Repeat(ActivityType.Modify, page.Revision - 1);
            List<ActivityType> expectedArchive = page.IsDeleted ? [ActivityType.Delete] : [];
            List<ActivityType> expected = [ActivityType.Create, ..expectedEdits, ..expectedArchive];

            events.Should().OnlyContain(record => record.EventKey == EventKeys.EntityActivityRecorded && record.WorkspaceId == page.WorkspaceId);
            activityTypes.Should().Equal(expected);
        }

        Context.Pages.Should().Contain(page => page.IsDeleted);
        Context.ActivityEntries.Should().Contain(entry => entry.EntityType == EntityType.Page && entry.ActivityType == ActivityType.Create);
        Context.ActivityEntries.Should().Contain(entry => entry.EntityType == EntityType.Page && entry.ActivityType == ActivityType.Modify);
    }

    private IEnumerable<ExpectedLink> ExpectedLinksOf(Page page)
    {
        foreach (var reference in PageReferenceParser.Parse(page.Body))
        {
            var task = reference.Kind == PageLinkTargetType.Task ? FindTask(page.WorkspaceId, reference.Key) : null;
            var target = reference.Kind == PageLinkTargetType.Page ? FindPage(page.WorkspaceId, reference.Key) : null;
            var isOtherPage = target is not null && target.Id != page.Id;

            if (task is not null)
            {
                yield return new ExpectedLink
                {
                    PageId = page.Id,
                    TargetType = PageLinkTargetType.Task,
                    TargetId = task.Id.ToString(),
                    Snippet = reference.Snippet,
                };
            }

            if (isOtherPage)
            {
                yield return new ExpectedLink
                {
                    PageId = page.Id,
                    TargetType = PageLinkTargetType.Page,
                    TargetId = target!.Id.ToString(),
                    Snippet = reference.Snippet,
                };
            }
        }
    }

    private PageReviewReason? ReviewReasonOf(Page page, PageReviewWindow window)
    {
        var links = Context.PageLinks.Where(link => link.PageId == page.Id).ToList();
        var hasBrokenLink = links.Any(IsBroken);
        var lastTouchedAt = Max(page.ReviewedAt ?? page.CreatedAt, page.UpdatedAt ?? page.CreatedAt);
        var isStale = lastTouchedAt < window.StaleBefore;
        var reviewedOrCreatedAt = page.ReviewedAt ?? page.CreatedAt;
        var hasRecentVisit = Context.PageVisits.Any(visit => visit.PageId == page.Id && visit.VisitedAt >= window.UnvisitedBefore);
        var isUnvisited = reviewedOrCreatedAt < window.UnvisitedBefore && !hasRecentVisit;

        if (hasBrokenLink)
        {
            return PageReviewReason.BrokenLinks;
        }

        if (isStale)
        {
            return PageReviewReason.Stale;
        }

        return isUnvisited ? PageReviewReason.Unvisited : null;
    }

    private bool IsBroken(PageLink link)
    {
        var targetId = int.Parse(link.TargetId);
        var isTaskLink = link.TargetType == PageLinkTargetType.Task;
        var task = isTaskLink ? Context.Tasks.SingleOrDefault(item => item.Id == targetId) : null;
        var page = isTaskLink ? null : Context.Pages.SingleOrDefault(item => item.Id == targetId);
        var isBrokenTaskLink = isTaskLink && task?.IsDeleted == true;
        var isBrokenPageLink = !isTaskLink && (page is null || page.IsDeleted);

        return isBrokenTaskLink || isBrokenPageLink;
    }

    private ProjectTask? FindTask(int workspaceId, string systemId)
    {
        return Context.Tasks.SingleOrDefault(task =>
            task.WorkspaceId == workspaceId &&
            !task.IsDeleted &&
            $"{task.Project!.Key}-{task.ProjectScopeId}".Equals(systemId, StringComparison.OrdinalIgnoreCase));
    }

    private Page? FindPage(int workspaceId, string key)
    {
        return Context.Pages.SingleOrDefault(page => page.Id.ToString() == key && page.WorkspaceId == workspaceId);
    }

    private static DateTime Max(DateTime first, DateTime second) => first > second ? first : second;
}
