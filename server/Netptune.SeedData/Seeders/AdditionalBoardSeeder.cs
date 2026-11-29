using Netptune.Core.Authorization;
using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Meta;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class AdditionalBoardSeeder : ISeeder
{
    private sealed record ColumnSeed(string Name, string? StatusKey);

    private sealed record BoardSeed
    {
        public required string ProjectKey { get; init; }

        public required string Name { get; init; }

        public required string Color { get; init; }

        public required ColumnSeed[] Columns { get; init; }

        public required Func<SeedContext, ProjectTask, bool> Includes { get; init; }
    }

    private static readonly string[] TriageTags = ["Bug", "Urgent", "Security"];

    private static readonly int[] OnCallScopeIds = [8, 11, 23, 24, 26, 31];

    private static readonly BoardSeed[] Seeds =
    [
        new BoardSeed
        {
            ProjectKey = "PAT",
            Name = "Bug triage",
            Color = "red",
            Columns =
            [
                new ColumnSeed("New", "new"),
                new ColumnSeed("Triaged", null),
                new ColumnSeed("Fixing", "in-progress"),
                new ColumnSeed("Verified", "complete"),
            ],
            Includes = HasTriageTag,
        },
        new BoardSeed
        {
            ProjectKey = "INF",
            Name = "On-call",
            Color = "amber",
            Columns =
            [
                new ColumnSeed("Paged", "new"),
                new ColumnSeed("Investigating", "in-progress"),
                new ColumnSeed("Waiting on vendor", "on-hold"),
                new ColumnSeed("Resolved", "complete"),
            ],
            Includes = (_, task) => OnCallScopeIds.Contains(task.ProjectScopeId),
        },
    ];

    private static bool HasTriageTag(SeedContext context, ProjectTask task)
    {
        return context.TaskTags.Any(taskTag => taskTag.ProjectTask == task && TriageTags.Contains(taskTag.Tag!.Name));
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var boards = new List<Board>();
        var groups = new List<BoardGroup>();
        var placements = new List<ProjectTaskInBoardGroup>();

        foreach (var seed in Seeds)
        {
            var project = context.ProjectByKey(seed.ProjectKey);
            var workspace = project.Workspace!;
            var owner = context.MemberWithRole(workspace, WorkspaceRole.Admin);
            var board = new Board
            {
                Name = seed.Name,
                Identifier = seed.Name.ToUrlSlug(),
                BoardType = BoardType.UserDefined,
                MetaInfo = new BoardMeta { Color = seed.Color },
                Owner = owner,
                Project = project,
                Workspace = workspace,
            };
            var columns = seed.Columns.Select((column, index) => new BoardGroup
            {
                Name = column.Name,
                SortOrder = index,
                Board = board,
                Owner = owner,
                Workspace = workspace,
                Status = column.StatusKey is null ? null : context.StatusByKey(workspace, column.StatusKey),
            }).ToList();
            var tasks = context.Tasks
                .Where(task => task.Project == project && seed.Includes(context, task))
                .OrderBy(task => task.ProjectScopeId)
                .ToList();

            boards.Add(board);
            groups.AddRange(columns);

            foreach (var task in tasks)
            {
                var column = columns.FirstOrDefault(group => group.Status == task.Status) ?? columns[0];
                var sortOrder = placements.Count(placement => placement.BoardGroup == column);

                placements.Add(new ProjectTaskInBoardGroup
                {
                    ProjectTask = task,
                    BoardGroup = column,
                    SortOrder = sortOrder,
                });
            }
        }

        context.Boards.AddRange(boards);
        context.BoardGroups.AddRange(groups);
        context.TaskBoardGroups.AddRange(placements);

        await dbContext.Boards.AddRangeAsync(boards, ct);
        await dbContext.BoardGroups.AddRangeAsync(groups, ct);
        await dbContext.ProjectTaskInBoardGroups.AddRangeAsync(placements, ct);
    }
}
