using Netptune.Core.Entities;
using Netptune.Core.Models.Pages;
using Netptune.Core.ViewModels.ProjectTasks;

namespace Netptune.SeedData.Pages;

public static class SeedPageLinks
{
    public static Task<List<PageLink>> Build(
        SeedContext context,
        Workspace workspace,
        IReadOnlyList<PageLinkSource> sources,
        CancellationToken cancellationToken)
    {
        var lookup = new SeedContextTargetLookup(context);
        var scope = new PageLinkScope(workspace.Id, workspace.Slug);

        return PageLinkRebuilder.Extract(sources, scope, lookup, cancellationToken);
    }

    private sealed class SeedContextTargetLookup : IPageLinkTargetLookup
    {
        private readonly SeedContext Context;

        public SeedContextTargetLookup(SeedContext context)
        {
            Context = context;
        }

        public Task<List<TaskViewModel>> FindTasksBySystemId(
            IReadOnlyCollection<string> systemIds,
            string workspaceKey,
            CancellationToken cancellationToken)
        {
            var wantedSystemIds = systemIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var tasks = Context.Tasks
                .Where(task => task.Workspace!.Slug == workspaceKey && !task.IsDeleted)
                .Select(task => new TaskViewModel
                {
                    Id = task.Id,
                    Name = task.Name,
                    ProjectScopeId = task.ProjectScopeId,
                    SystemId = $"{task.Project!.Key}-{task.ProjectScopeId}",
                })
                .Where(task => wantedSystemIds.Contains(task.SystemId))
                .ToList();

            return Task.FromResult(tasks);
        }

        public Task<List<int>> FindLivePageIds(
            IReadOnlyCollection<int> pageIds,
            int workspaceId,
            CancellationToken cancellationToken)
        {
            var wantedIds = pageIds.ToHashSet();
            var livePageIds = Context.Pages
                .Where(page => wantedIds.Contains(page.Id) && page.WorkspaceId == workspaceId && !page.IsDeleted)
                .Select(page => page.Id)
                .ToList();

            return Task.FromResult(livePageIds);
        }
    }
}
