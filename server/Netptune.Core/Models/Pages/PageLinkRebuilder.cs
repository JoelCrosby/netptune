using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.ProjectTasks;

namespace Netptune.Core.Models.Pages;

public sealed record PageLinkSource(int PageId, string? Body);

public sealed record PageLinkScope(int WorkspaceId, string WorkspaceKey);

internal interface IPageLinkTargetLookup
{
    Task<List<TaskViewModel>> FindTasksBySystemId(IReadOnlyCollection<string> systemIds, string workspaceKey, CancellationToken cancellationToken);

    Task<List<int>> FindLivePageIds(IReadOnlyCollection<int> pageIds, int workspaceId, CancellationToken cancellationToken);
}

public static class PageLinkRebuilder
{
    public static async Task Rebuild(INetptuneUnitOfWork unitOfWork, PageContentUpdate update, CancellationToken cancellationToken)
    {
        var source = new PageLinkSource(update.PageId, update.Body);
        var scope = new PageLinkScope(update.WorkspaceId, update.WorkspaceKey);
        var lookup = LookupFor(unitOfWork);
        var links = await Extract([source], scope, lookup, cancellationToken);

        await unitOfWork.PageLinks.ReplaceExtracted(update.PageId, links, cancellationToken);
    }

    public static async Task BuildForNewPages(
        INetptuneUnitOfWork unitOfWork,
        IReadOnlyList<PageLinkSource> sources,
        PageLinkScope scope,
        CancellationToken cancellationToken)
    {
        var lookup = LookupFor(unitOfWork);
        var links = await Extract(sources, scope, lookup, cancellationToken);

        if (links.Count == 0)
        {
            return;
        }

        await unitOfWork.PageLinks.AddRangeAsync(links, cancellationToken);
    }

    internal static async Task<List<PageLink>> Extract(
        IReadOnlyList<PageLinkSource> sources,
        PageLinkScope scope,
        IPageLinkTargetLookup lookup,
        CancellationToken cancellationToken)
    {
        var references = sources
            .SelectMany(source => PageReferenceParser.Parse(source.Body).Select(reference => new SourcedReference(source.PageId, reference)))
            .ToList();
        var taskReferences = references.Where(sourced => sourced.Reference.Kind == PageLinkTargetType.Task).ToList();
        var pageReferences = references.Where(sourced => sourced.Reference.Kind == PageLinkTargetType.Page).ToList();

        var taskLinks = await ResolveTaskLinks(lookup, scope, taskReferences, cancellationToken);
        var pageLinks = await ResolvePageLinks(lookup, scope, pageReferences, cancellationToken);
        var links = taskLinks.Concat(pageLinks).ToList();

        return links;
    }

    private static UnitOfWorkTargetLookup LookupFor(INetptuneUnitOfWork unitOfWork) => new(unitOfWork);

    private static async Task<List<PageLink>> ResolveTaskLinks(
        IPageLinkTargetLookup lookup,
        PageLinkScope scope,
        List<SourcedReference> references,
        CancellationToken cancellationToken)
    {
        if (references.Count == 0)
        {
            return [];
        }

        var systemIds = references.Select(sourced => sourced.Reference.Key).Distinct().ToList();
        var tasks = await lookup.FindTasksBySystemId(systemIds, scope.WorkspaceKey, cancellationToken);
        var taskIdsBySystemId = tasks
            .GroupBy(task => task.SystemId.ToLowerInvariant())
            .ToDictionary(group => group.Key, group => group.First().Id);

        return references
            .Where(sourced => taskIdsBySystemId.ContainsKey(sourced.Reference.Key))
            .Select(sourced => ToLink(sourced, PageLinkTargetType.Task, taskIdsBySystemId[sourced.Reference.Key]))
            .ToList();
    }

    private static async Task<List<PageLink>> ResolvePageLinks(
        IPageLinkTargetLookup lookup,
        PageLinkScope scope,
        List<SourcedReference> references,
        CancellationToken cancellationToken)
    {
        var numbered = references
            .Select(sourced => (Id: ParsePageId(sourced.Reference.Key), Sourced: sourced))
            .Where(pair => pair.Id > 0 && pair.Id != pair.Sourced.PageId)
            .ToList();

        if (numbered.Count == 0)
        {
            return [];
        }

        var referencedIds = numbered.Select(pair => pair.Id).Distinct().ToList();
        var existingIds = await lookup.FindLivePageIds(referencedIds, scope.WorkspaceId, cancellationToken);
        var existing = existingIds.ToHashSet();

        return numbered
            .Where(pair => existing.Contains(pair.Id))
            .Select(pair => ToLink(pair.Sourced, PageLinkTargetType.Page, pair.Id))
            .ToList();
    }

    private static int ParsePageId(string key)
    {
        var isNumber = int.TryParse(key, out var id);

        return isNumber ? id : 0;
    }

    private static PageLink ToLink(SourcedReference sourced, PageLinkTargetType targetType, int targetId)
    {
        return new PageLink
        {
            PageId = sourced.PageId,
            TargetType = targetType,
            TargetId = targetId.ToString(),
            Snippet = sourced.Reference.Snippet,
            IsExplicit = false,
        };
    }

    private sealed record SourcedReference(int PageId, PageReference Reference);

    private sealed class UnitOfWorkTargetLookup : IPageLinkTargetLookup
    {
        private readonly INetptuneUnitOfWork UnitOfWork;

        public UnitOfWorkTargetLookup(INetptuneUnitOfWork unitOfWork)
        {
            UnitOfWork = unitOfWork;
        }

        public Task<List<TaskViewModel>> FindTasksBySystemId(
            IReadOnlyCollection<string> systemIds,
            string workspaceKey,
            CancellationToken cancellationToken)
        {
            return UnitOfWork.Tasks.GetTaskViewModels(systemIds, workspaceKey, cancellationToken);
        }

        public Task<List<int>> FindLivePageIds(
            IReadOnlyCollection<int> pageIds,
            int workspaceId,
            CancellationToken cancellationToken)
        {
            return UnitOfWork.Pages.GetExistingIds(pageIds, workspaceId, cancellationToken);
        }
    }
}
