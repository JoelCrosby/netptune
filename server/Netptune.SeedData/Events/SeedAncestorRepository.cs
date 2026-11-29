using Netptune.Core.Entities;
using Netptune.Core.Models.Activity;
using Netptune.Core.Repositories;

namespace Netptune.SeedData.Events;

// AncestorRepository's joins, answered from the seeded rows so ActivityAncestorResolver can run before they exist.
public sealed class SeedAncestorRepository : IAncestorRepository
{
    private readonly SeedContext Context;

    public SeedAncestorRepository(SeedContext context)
    {
        Context = context;
    }

    public Task<ActivityAncestors> GetProjectTaskAncestors(int taskId, CancellationToken cancellationToken = default)
    {
        var placement = Context.TaskBoardGroups.FirstOrDefault(item => item.ProjectTask!.Id == taskId);

        if (placement is null)
        {
            return Task.FromResult(new ActivityAncestors());
        }

        var ancestors = BoardGroupAncestors(placement.BoardGroup!);

        ancestors.TaskId = taskId;
        ancestors.TaskScopeId = placement.ProjectTask!.ProjectScopeId;

        return Task.FromResult(ancestors);
    }

    public Task<ActivityAncestors> GetBoardGroupAncestors(int boardGroupId, CancellationToken cancellationToken = default)
    {
        var boardGroup = Context.BoardGroups.FirstOrDefault(item => item.Id == boardGroupId);
        var ancestors = boardGroup is null ? new ActivityAncestors() : BoardGroupAncestors(boardGroup);

        return Task.FromResult(ancestors);
    }

    public Task<ActivityAncestors> GetBoardAncestors(int boardId, CancellationToken cancellationToken = default)
    {
        var board = Context.Boards.FirstOrDefault(item => item.Id == boardId);
        var ancestors = board is null ? new ActivityAncestors() : BoardAncestors(board);

        return Task.FromResult(ancestors);
    }

    public Task<ActivityAncestors> GetProjectAncestors(int projectId, CancellationToken cancellationToken = default)
    {
        var project = Context.Projects.FirstOrDefault(item => item.Id == projectId);
        var ancestors = project is null ? new ActivityAncestors() : ProjectAncestors(project);

        return Task.FromResult(ancestors);
    }

    public Task<ActivityAncestors> GetSprintAncestors(int sprintId, CancellationToken cancellationToken = default)
    {
        var sprint = Context.Sprints.FirstOrDefault(item => item.Id == sprintId);
        var ancestors = sprint is null ? new ActivityAncestors() : ProjectAncestors(sprint.Project!);

        return Task.FromResult(ancestors);
    }

    public Task<Dictionary<int, TaskScopes>> GetTaskScopes(IReadOnlyCollection<int> taskIds, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("Seeded activity only resolves ancestors.");
    }

    private ActivityAncestors BoardGroupAncestors(BoardGroup boardGroup)
    {
        var ancestors = BoardAncestors(boardGroup.Board!);

        ancestors.BoardGroupId = boardGroup.Id;

        return ancestors;
    }

    private ActivityAncestors BoardAncestors(Board board)
    {
        var ancestors = ProjectAncestors(board.Project!);

        ancestors.BoardId = board.Id;
        ancestors.BoardKey = board.Identifier;

        return ancestors;
    }

    private ActivityAncestors ProjectAncestors(Project project)
    {
        var workspace = Context.Workspaces.Single(item => item.Id == project.WorkspaceId);

        return new ActivityAncestors
        {
            ProjectId = project.Id,
            ProjectKey = project.Key,
            WorkspaceId = workspace.Id,
            WorkspaceKey = workspace.Slug,
        };
    }
}
