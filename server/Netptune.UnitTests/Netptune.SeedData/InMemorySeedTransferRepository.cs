using Netptune.Core.Entities;
using Netptune.SeedData;
using Netptune.Transfer.Repositories;

namespace Netptune.UnitTests.Netptune.SeedData;

// Stands in for TransferRepository, which reads the committed database, by serving the tasks the harness seeded.
// Only the filters the seeded export uses are supported.
public sealed class InMemorySeedTransferRepository : ITransferRepository
{
    private readonly SeedContext Context;

    public InMemorySeedTransferRepository(SeedContext context)
    {
        Context = context;
    }

    public Task<List<TransferTaskRow>> GetTaskPage(TransferTaskFilter filter, int afterId, int take, CancellationToken cancellationToken = default)
    {
        ThrowIfUnsupported(filter);

        var matching = Context.Tasks
            .Where(task => task.Workspace!.Id == filter.WorkspaceId && task.Id > afterId)
            .Where(task => Matches(task, filter))
            .OrderBy(task => task.Id)
            .ToList();
        var rows = matching
            .Take(take)
            .Select(task => ToRow(task, matching.Count))
            .ToList();

        return Task.FromResult(rows);
    }

    public Task<int?> ResolveSprintId(int workspaceId, string sprintRef, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("Seeded exports do not filter by sprint.");
    }

    private static void ThrowIfUnsupported(TransferTaskFilter filter)
    {
        var filtersByBoard = filter.BoardIdentifiers.Length > 0;
        var filtersBySprint = filter.SprintId is not null;
        var filtersByTerm = !string.IsNullOrWhiteSpace(filter.Term);
        var filtersByDate = filter.CreatedFrom is not null || filter.CreatedTo is not null || filter.UpdatedSince is not null;
        var isUnsupported = filtersByBoard || filtersBySprint || filtersByTerm || filtersByDate;

        if (isUnsupported)
        {
            throw new NotSupportedException("Seeded exports filter only by project, status, priority, tag and assignee.");
        }
    }

    private bool Matches(ProjectTask task, TransferTaskFilter filter)
    {
        var isVisible = filter.IncludeDeleted || !task.IsDeleted;
        var inProject = MatchesAny(filter.ProjectKeys, [task.Project!.Key]);
        var hasStatus = MatchesAny(filter.StatusKeys, [task.Status!.Key]);
        var inCategory = filter.StatusCategories.Length == 0 || filter.StatusCategories.Contains((int)task.Status.Category);
        var hasPriority = filter.Priorities.Length == 0 || task.Priority is { } priority && filter.Priorities.Contains(priority);
        var hasTag = MatchesAny(filter.Tags, TagNamesOf(task));
        var hasAssignee = MatchesAny(filter.AssigneeEmails, AssigneeEmailsOf(task));

        return isVisible && inProject && hasStatus && inCategory && hasPriority && hasTag && hasAssignee;
    }

    private static bool MatchesAny(string[] wanted, IReadOnlyCollection<string> actual)
    {
        if (wanted.Length == 0)
        {
            return true;
        }

        var wantedLowercase = wanted.Select(value => value.ToLowerInvariant()).ToHashSet();

        return actual.Any(value => wantedLowercase.Contains(value.ToLowerInvariant()));
    }

    private TransferTaskRow ToRow(ProjectTask task, int totalCount)
    {
        return new TransferTaskRow
        {
            Id = task.Id,
            TotalCount = totalCount,
            ProjectKey = task.Project!.Key,
            ProjectScopeId = task.ProjectScopeId,
            Name = task.Name,
            Description = task.Description,
            StatusKey = task.Status!.Key,
            Priority = task.Priority,
            EstimateType = task.EstimateType,
            EstimateValue = task.EstimateValue,
            StartDate = task.StartDate,
            DueDate = task.DueDate,
            SprintName = task.Sprint?.Name,
            SprintProjectKey = task.Sprint?.Project?.Key,
            CreatedByEmail = task.CreatedByUser?.Email,
            CreatedAt = task.CreatedAt,
            UpdatedAt = task.UpdatedAt,
            AssigneeEmails = AssigneeEmailsOf(task).ToArray(),
            TagNames = TagNamesOf(task).ToArray(),
        };
    }

    private List<string> AssigneeEmailsOf(ProjectTask task)
    {
        return Context.TaskAssignees
            .Where(assignee => assignee.ProjectTask == task)
            .Select(assignee => assignee.User.Email!)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private List<string> TagNamesOf(ProjectTask task)
    {
        return Context.TaskTags
            .Where(taskTag => taskTag.ProjectTask == task && !taskTag.Tag!.IsDeleted)
            .Select(taskTag => taskTag.Tag!.Name)
            .Order(StringComparer.Ordinal)
            .ToList();
    }
}
