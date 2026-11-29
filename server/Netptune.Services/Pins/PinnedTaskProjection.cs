using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Models.Pins;
using Netptune.Core.Services.Pins;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Pins;

namespace Netptune.Services.Pins;

public sealed class PinnedTaskProjection : IPinnedTaskProjection
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public PinnedTaskProjection(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    public async Task<List<PinnedTaskViewModel>> Build(
        IReadOnlyCollection<TaskPin> pins,
        PinProjectionScope scope,
        CancellationToken cancellationToken)
    {
        if (pins.Count == 0)
        {
            return [];
        }

        var candidateTaskIds = pins.Select(pin => pin.ProjectTaskId).Distinct().ToList();
        var readableTaskIds = await UnitOfWork.Tasks.GetValidTaskIdsInWorkspace(candidateTaskIds, scope.WorkspaceId, cancellationToken);
        var readable = readableTaskIds.ToHashSet();
        var visiblePins = pins.Where(pin => readable.Contains(pin.ProjectTaskId)).ToList();

        if (visiblePins.Count == 0)
        {
            return [];
        }

        var names = await ResolveScopeNames(visiblePins, scope.WorkspaceId, cancellationToken);
        var tasks = await UnitOfWork.Tasks.GetTaskViewModels(readableTaskIds, cancellationToken);
        var tasksById = tasks.ToDictionary(task => task.Id);

        return visiblePins
            .Where(pin => tasksById.ContainsKey(pin.ProjectTaskId))
            .GroupBy(pin => pin.ProjectTaskId)
            .OrderBy(group => group.Min(pin => pin.SortOrder))
            .ThenByDescending(group => group.Max(pin => pin.CreatedAt))
            .Select(group => new PinnedTaskViewModel
            {
                Task = tasksById[group.Key],
                Pins = group
                    .OrderBy(pin => pin.Scope)
                    .Select(pin => ToViewModel(pin, names, scope))
                    .ToList(),
            })
            .ToList();
    }

    public TaskPinViewModel ToViewModel(TaskPin pin, ScopeNameLookup names, PinProjectionScope scope)
    {
        // A personal pin only ever belongs to the caller, so an anonymous reader — who never sees one
        // anyway — cannot end up holding rights over it.
        var isOwnPersonalPin = scope.UserId is not null && pin.CreatedByUserId == scope.UserId;
        var canUnpin = pin.Scope == TaskPinScope.User ? isOwnPersonalPin : scope.Rights.For(pin.Scope);

        return new TaskPinViewModel
        {
            Id = pin.Id,
            TaskId = pin.ProjectTaskId,
            Scope = pin.Scope,
            ScopeEntityId = pin.ScopeEntityId,
            ScopeName = names.Resolve(pin.Scope, pin.ScopeEntityId),
            SortOrder = pin.SortOrder,
            CanUnpin = canUnpin,
            CreatedAt = pin.CreatedAt,
            CreatedByUserId = pin.CreatedByUserId,
        };
    }

    public async Task<ScopeNameLookup> ResolveScopeNames(
        IReadOnlyCollection<TaskPin> pins,
        int workspaceId,
        CancellationToken cancellationToken)
    {
        var boardIds = ScopeIds(pins, TaskPinScope.Board);
        var projectIds = ScopeIds(pins, TaskPinScope.Project);
        var boards = await UnitOfWork.Boards.GetAllByIdAsync(boardIds, true, cancellationToken);
        var projects = await UnitOfWork.Projects.GetAllByIdAsync(projectIds, true, cancellationToken);
        var workspace = await UnitOfWork.Workspaces.GetAsync(workspaceId, true, cancellationToken);

        return new ScopeNameLookup
        {
            Boards = boards.ToDictionary(board => board.Id, board => board.Name),
            Projects = projects.ToDictionary(project => project.Id, project => project.Name),
            WorkspaceName = workspace?.Name ?? string.Empty,
        };
    }

    private static List<int> ScopeIds(IReadOnlyCollection<TaskPin> pins, TaskPinScope scope)
    {
        return pins
            .Where(pin => pin.Scope == scope)
            .Select(pin => pin.ScopeEntityId)
            .Distinct()
            .ToList();
    }
}
