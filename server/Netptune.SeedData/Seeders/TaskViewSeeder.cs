using System.Globalization;
using System.Text.Json;

using Netptune.Core.Constants;
using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Data.Contexts;
using Netptune.Query.Model;
using Netptune.Query.Views;

namespace Netptune.SeedData.Seeders;

public sealed class TaskViewSeeder : ISeeder
{
    public const string MyOpenWork = "My open work";
    public const string Overdue = "Overdue";

    private sealed record ViewSeed
    {
        public required string Name { get; init; }

        public required string Description { get; init; }

        public required bool IsShared { get; init; }

        public required TaskViewDefinition Definition { get; init; }
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var loginUser = context.Users[0];
        var acme = context.WorkspaceBySlug("acme-corp");
        var createdAt = context.Now.AddDays(-9);
        var seeds = BuildSeeds(context, acme, loginUser);

        var views = seeds.Select((seed, index) => new TaskView
        {
            Name = seed.Name,
            Description = seed.Description,
            Slug = SeedSlugs.WithStableSuffix(seed.Name, $"{acme.Slug}/view/{seed.Name}"),
            Definition = JsonSerializer.SerializeToDocument(seed.Definition, JsonOptions.Default),
            IsShared = seed.IsShared,
            WorkspaceId = acme.Id,
            CreatedByUserId = loginUser.Id,
            ModifiedByUserId = loginUser.Id,
            OwnerId = loginUser.Id,
            CreatedAt = createdAt.AddDays(index),
        });

        context.TaskViews.AddRange(views);

        await dbContext.TaskViews.AddRangeAsync(context.TaskViews, ct);
    }

    private static List<ViewSeed> BuildSeeds(SeedContext context, Workspace workspace, AppUser loginUser)
    {
        var notDone = Condition(TaskFieldKeys.StatusCategory, QueryOperator.NotEquals, Number(StatusCategory.Done));
        var blocksType = context.RelationTypes.Single(type => type.Workspace == workspace && type.Key == "blocks");
        var activeSprintIds = context.Sprints
            .Where(sprint => sprint.Workspace == workspace && sprint.Status == SprintStatus.Active)
            .Select(sprint => sprint.Id.ToString(CultureInfo.InvariantCulture))
            .ToList();
        var highPriorities = new List<string> { Number(TaskPriority.High), Number(TaskPriority.Critical) };

        return
        [
            new ViewSeed
            {
                Name = MyOpenWork,
                Description = "Everything assigned to me that is not finished yet.",
                IsShared = false,
                Definition = Definition(
                    [Condition(TaskFieldKeys.Assignees, QueryOperator.In, loginUser.Id), notDone],
                    new TaskViewDisplay { SortBy = "priority", SortDirection = "desc" }),
            },
            new ViewSeed
            {
                Name = "High priority unscheduled",
                Description = "High and critical work with no due date, for the weekly triage.",
                IsShared = true,
                Definition = Definition(
                    [
                        Condition(TaskFieldKeys.Priority, QueryOperator.In, [.. highPriorities]),
                        Condition(TaskFieldKeys.DueDate, QueryOperator.IsEmpty),
                        notDone,
                    ],
                    new TaskViewDisplay { SortBy = "priority", SortDirection = "desc" }),
            },
            new ViewSeed
            {
                Name = "Blocked in current sprint",
                Description = "Tasks in an active sprint that something else is still blocking.",
                IsShared = true,
                Definition = Definition(
                    [
                        Condition(TaskFieldKeys.Sprint, QueryOperator.In, [.. activeSprintIds]),
                        Condition(TaskFieldKeys.Relations, QueryOperator.In, $"{blocksType.Id}:target"),
                        notDone,
                    ],
                    new TaskViewDisplay { SortBy = "systemId", SortDirection = "asc" }),
            },
            new ViewSeed
            {
                Name = Overdue,
                Description = "Open tasks past their due date, oldest first.",
                IsShared = true,
                Definition = Definition(
                    [Condition(TaskFieldKeys.DueDate, QueryOperator.IsOverdue)],
                    new TaskViewDisplay
                    {
                        Columns = Columns("systemId", "name", "assignees", "dueDate", "priority", "status"),
                        SortBy = "dueDate",
                        SortDirection = "asc",
                        PageSize = 50,
                    }),
            },
        ];
    }

    private static TaskViewDefinition Definition(List<QueryCondition> conditions, TaskViewDisplay display)
    {
        return new TaskViewDefinition
        {
            Query = new QueryGroup { Operator = QueryGroupOperator.All, Conditions = conditions },
            Display = display,
        };
    }

    private static QueryCondition Condition(string field, QueryOperator queryOperator, params string[] values)
    {
        return new QueryCondition { Field = field, Operator = queryOperator, Values = [.. values] };
    }

    private static List<TaskViewColumn> Columns(params string[] ids)
    {
        return ids.Select(id => new TaskViewColumn { Id = id }).ToList();
    }

    private static string Number<TEnum>(TEnum value) where TEnum : struct, Enum
    {
        return Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
    }
}
