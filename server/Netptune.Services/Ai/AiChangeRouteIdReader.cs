using Netptune.Core.Entities;
using Netptune.Core.Services.Ai;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Ai;

namespace Netptune.Services.Ai;

public sealed class AiChangeRouteIdReader : IAiChangeRouteIdReader
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public AiChangeRouteIdReader(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    public async Task<AiChangeRouteIds> Read(
        IReadOnlyCollection<AiProposedChange> changes,
        CancellationToken cancellationToken)
    {
        var taskIds = AiChangeRouteIds.CollectIds(changes, AiChangeRouteIds.Task);
        var projectIds = AiChangeRouteIds.CollectIds(changes, AiChangeRouteIds.Project);
        var boardIds = AiChangeRouteIds.CollectIds(changes, AiChangeRouteIds.Board);
        var sprintIds = AiChangeRouteIds.CollectIds(changes, AiChangeRouteIds.Sprint);
        var pageIds = AiChangeRouteIds.CollectIds(changes, AiChangeRouteIds.Page);

        var tasks = await UnitOfWork.Tasks.GetTaskViewModels(taskIds, cancellationToken);
        var projects = projectIds.Count == 0 ? [] : await UnitOfWork.Projects.GetAllByIdAsync(projectIds, true, cancellationToken);
        var boards = boardIds.Count == 0 ? [] : await UnitOfWork.Boards.GetAllByIdAsync(boardIds, true, cancellationToken);
        var sprints = sprintIds.Count == 0 ? [] : await UnitOfWork.Sprints.GetAllByIdAsync(sprintIds, true, cancellationToken);
        var pages = pageIds.Count == 0 ? [] : await UnitOfWork.Pages.GetAllByIdAsync(pageIds, true, cancellationToken);

        return new AiChangeRouteIds
        {
            Tasks = tasks.ToDictionary(task => task.Id, task => task.SystemId),
            Projects = projects.ToDictionary(project => project.Id, project => project.Key),
            Boards = boards.ToDictionary(board => board.Id, board => board.Identifier),
            Sprints = sprints.ToDictionary(sprint => sprint.Id, sprint => sprint.Identifier),
            Pages = pages.ToDictionary(page => page.Id, page => page.Slug),
        };
    }
}
