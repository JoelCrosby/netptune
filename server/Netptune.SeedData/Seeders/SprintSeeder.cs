using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class SprintSeeder : ISeeder
{
    private const int CompletedSprintTaskCount = 6;
    private const int ActiveSprintTaskCount = 8;
    private const int PlanningSprintTaskCount = 4;

    public const int ActiveCompletedTaskCount = 2;
    public const int ActiveInProgressTaskCount = 3;

    private const int ActiveOverdueOpenTaskCount = 4;

    private static readonly decimal[] StoryPointEstimates = [3, 5, 2, 8, 3, 5, 1, 3];

    private sealed record SprintSeed(string Name, string Goal);

    private static readonly Dictionary<string, (SprintSeed Completed, SprintSeed Active)> ProjectSprints = new()
    {
        ["PAT"] = (
            new SprintSeed(
                "Identity and Access Hardening",
                "Close the highest-risk authentication and authorization gaps across the public API."),
            new SprintSeed(
                "Resilient API Delivery",
                "Improve API reliability under retries, traffic spikes, and third-party service failures.")),
        ["MOB"] = (
            new SprintSeed(
                "Mobile Stability Release",
                "Resolve the most disruptive iOS and Android crashes and strengthen release confidence."),
            new SprintSeed(
                "Offline-First Experience",
                "Make core task workflows reliable on slow or intermittent mobile connections.")),
        ["DSH"] = (
            new SprintSeed(
                "Trusted Metrics Foundation",
                "Standardise product metrics and remove inconsistencies from the analytics pipeline."),
            new SprintSeed(
                "Executive Reporting",
                "Deliver decision-ready dashboards for product, revenue, and customer health.")),
        ["MKT"] = (
            new SprintSeed(
                "Conversion Foundations",
                "Improve landing-page performance, accessibility, and the reliability of conversion tracking."),
            new SprintSeed(
                "Organic Growth Launch",
                "Publish the next search-led content release and strengthen technical SEO coverage.")),
        ["CLI"] = (
            new SprintSeed(
                "Workspace Automation",
                "Automate common project setup and workspace maintenance tasks in the CLI."),
            new SprintSeed(
                "Developer Workflow Polish",
                "Reduce friction in everyday commands with clearer output, safer defaults, and faster execution.")),
        ["CMP"] = (
            new SprintSeed(
                "Accessible Foundations",
                "Bring core interaction components in line with keyboard and screen-reader expectations."),
            new SprintSeed(
                "Design System Adoption",
                "Expand documented component coverage and make adoption easier across product teams.")),
        ["INF"] = (
            new SprintSeed(
                "Cluster Reliability",
                "Remove the largest availability risks from the Kubernetes and cloud platform."),
            new SprintSeed(
                "Safer Delivery Pipelines",
                "Improve deployment confidence with stronger validation, rollback, and environment controls.")),
        ["MON"] = (
            new SprintSeed(
                "Actionable Alerting",
                "Reduce noisy alerts and make every page carry enough context for an effective response."),
            new SprintSeed(
                "End-to-End Observability",
                "Close tracing and dashboard gaps across user requests, background work, and infrastructure.")),
    };

    private static readonly Dictionary<string, SprintSeed[]> PlanningSprints = new()
    {
        ["PAT"] =
        [
            new SprintSeed(
                "Partner Integration Readiness",
                "Give integration partners stable versioning, clear errors, and a documented contract."),
            new SprintSeed(
                "Webhook Reliability",
                "Make webhook delivery safe to retry, verifiable by receivers, and visible when it fails."),
        ],
        ["MOB"] =
        [
            new SprintSeed(
                "Accessibility and Polish",
                "Close the remaining screen reader and dynamic type gaps before the store feature review."),
        ],
        ["DSH"] =
        [
            new SprintSeed(
                "Self-Serve Insights",
                "Let teams build and share their own views without asking the data team."),
            new SprintSeed(
                "Dashboard Performance",
                "Bring every dashboard's first load under two seconds on large workspaces."),
        ],
        ["MKT"] =
        [
            new SprintSeed(
                "Content Discovery",
                "Help visitors find related posts and come back through feeds and series navigation."),
        ],
        ["CLI"] =
        [
            new SprintSeed(
                "Scripting Support",
                "Make every command predictable in CI with stable output formats and exit codes."),
            new SprintSeed(
                "Extensibility",
                "Ship a plugin interface third parties can build on without forking the CLI."),
        ],
        ["CMP"] =
        [
            new SprintSeed(
                "Theming and Tokens",
                "Let product teams theme the library through tokens instead of overriding styles."),
        ],
        ["INF"] =
        [
            new SprintSeed(
                "Cost and Capacity",
                "Understand where cluster spend goes and right-size the node pools."),
            new SprintSeed(
                "Zero-Trust Networking",
                "Encrypt and authorise all service-to-service traffic inside the cluster."),
        ],
        ["MON"] =
        [
            new SprintSeed(
                "Tracing Coverage",
                "Follow a request from the browser through queues and workers in one trace."),
        ],
    };

    private static readonly (string ProjectKey, SprintSeed Seed) CancelledSprint = (
        "MOB",
        new SprintSeed(
            "Tablet Layout Refresh",
            "Redesign the tablet layouts. Dropped in favour of the offline work after customer interviews."));

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var activeStart = StartOfWeek(context.Now.Date).AddDays(-7);
        var activeEnd = activeStart.AddDays(13);
        var completedStart = activeStart.AddDays(-14);
        var completedEnd = activeStart.AddDays(-1);

        foreach (var (project, projectIndex) in context.Projects.Select((project, index) => (project, index)))
        {
            var plan = ProjectSprints[project.Key];
            var contributors = context.ContributorsFor(project.Workspace!);
            var completedSprint = new Sprint
            {
                Name = plan.Completed.Name,
                Identifier = SprintIdentifier(project, plan.Completed),
                Goal = plan.Completed.Goal,
                Status = SprintStatus.Completed,
                StartDate = completedStart,
                StartedAt = completedStart,
                EndDate = completedEnd,
                CompletedAt = completedEnd,
                Project = project,
                Workspace = project.Workspace,
                Owner = contributors[projectIndex % contributors.Count],
            };
            var activeSprint = new Sprint
            {
                Name = plan.Active.Name,
                Identifier = SprintIdentifier(project, plan.Active),
                Goal = plan.Active.Goal,
                Status = SprintStatus.Active,
                StartDate = activeStart,
                StartedAt = activeStart,
                EndDate = activeEnd,
                Project = project,
                Workspace = project.Workspace,
                Owner = contributors[(projectIndex + 1) % contributors.Count],
            };
            var planningSprints = PlanningSprints[project.Key]
                .Select((seed, index) =>
                {
                    var startDate = activeEnd.AddDays(1 + index * 14);
                    var owner = contributors[(projectIndex + 2 + index) % contributors.Count];

                    return CreatePlanningSprint(project, seed, startDate, owner);
                })
                .ToList();

            context.Sprints.Add(completedSprint);
            context.Sprints.Add(activeSprint);
            context.Sprints.AddRange(planningSprints);

            AssignProjectTasks(context, project, completedSprint, activeSprint, planningSprints);
        }

        context.Sprints.Add(CreateCancelledSprint(context, completedStart.AddDays(-14)));

        EnsureSprintNamesAreUnique(context.Sprints);

        await dbContext.Sprints.AddRangeAsync(context.Sprints, ct);
    }

    private static string SprintIdentifier(Project project, SprintSeed seed)
    {
        return SeedSlugs.WithStableSuffix(seed.Name, $"sprint/{project.Key}/{seed.Name}", Sprint.IdentifierMaxLength);
    }

    private static Sprint CreatePlanningSprint(Project project, SprintSeed seed, DateTime startDate, AppUser owner)
    {
        return new Sprint
        {
            Name = seed.Name,
            Identifier = SprintIdentifier(project, seed),
            Goal = seed.Goal,
            Status = SprintStatus.Planning,
            StartDate = startDate,
            EndDate = startDate.AddDays(13),
            Project = project,
            Workspace = project.Workspace,
            Owner = owner,
        };
    }

    private static Sprint CreateCancelledSprint(SeedContext context, DateTime startDate)
    {
        var project = context.Projects.First(project => project.Key == CancelledSprint.ProjectKey);
        var contributors = context.ContributorsFor(project.Workspace!);
        var seed = CancelledSprint.Seed;

        return new Sprint
        {
            Name = seed.Name,
            Identifier = SprintIdentifier(project, seed),
            Goal = seed.Goal,
            Status = SprintStatus.Cancelled,
            StartDate = startDate,
            EndDate = startDate.AddDays(13),
            Project = project,
            Workspace = project.Workspace,
            Owner = contributors[0],
        };
    }

    private static void AssignProjectTasks(
        SeedContext context,
        Project project,
        Sprint completedSprint,
        Sprint activeSprint,
        IReadOnlyList<Sprint> planningSprints)
    {
        var projectTasks = context.Tasks.Where(task => task.Project == project).ToList();
        var completedStatus = FindStatus(context, project, StatusCategory.Done);
        var activeStatus = FindStatus(context, project, StatusCategory.Active);
        var todoStatus = FindStatus(context, project, StatusCategory.Todo);
        var completedStart = DateOnly.FromDateTime(completedSprint.StartDate);
        var completedEnd = DateOnly.FromDateTime(completedSprint.EndDate);
        var activeStart = DateOnly.FromDateTime(activeSprint.StartDate);
        var activeEnd = DateOnly.FromDateTime(activeSprint.EndDate);
        var today = DateOnly.FromDateTime(context.Now);

        var completedTasks = projectTasks.Take(CompletedSprintTaskCount).ToList();
        var activeTasks = projectTasks.Skip(CompletedSprintTaskCount).Take(ActiveSprintTaskCount).ToList();

        foreach (var (task, taskIndex) in completedTasks.Select((task, index) => (task, index)))
        {
            var taskStart = completedStart.AddDays(taskIndex * 2);
            var proposedDueDate = taskStart.AddDays(3);

            task.Sprint = completedSprint;
            task.EstimateType = EstimateType.StoryPoints;
            task.EstimateValue = StoryPointEstimates[taskIndex];
            task.StartDate = taskStart;
            task.DueDate = proposedDueDate > completedEnd ? completedEnd : proposedDueDate;
            task.Status = completedStatus;
        }

        foreach (var (task, taskIndex) in activeTasks.Select((task, index) => (task, index)))
        {
            var taskStart = activeStart.AddDays(taskIndex);

            task.Sprint = activeSprint;
            task.EstimateType = EstimateType.StoryPoints;
            task.EstimateValue = StoryPointEstimates[taskIndex];
            task.StartDate = taskStart;
            task.DueDate = ActiveTaskDueDate(taskIndex, taskStart, activeEnd, today);
            task.Status = taskIndex switch
            {
                < ActiveCompletedTaskCount => completedStatus,
                < ActiveCompletedTaskCount + ActiveInProgressTaskCount => activeStatus,
                _ => todoStatus,
            };
        }

        context.TasksAddedAfterSprintStart.Add(activeTasks[^1]);

        var backlogTasks = projectTasks.Skip(CompletedSprintTaskCount + ActiveSprintTaskCount).ToList();

        foreach (var (sprint, sprintIndex) in planningSprints.Select((sprint, index) => (sprint, index)))
        {
            var sprintTasks = backlogTasks.Skip(sprintIndex * PlanningSprintTaskCount).Take(PlanningSprintTaskCount);
            var sprintEnd = DateOnly.FromDateTime(sprint.EndDate);

            foreach (var (task, taskIndex) in sprintTasks.Select((task, index) => (task, index)))
            {
                task.Sprint = sprint;
                task.EstimateType = EstimateType.StoryPoints;
                task.EstimateValue = StoryPointEstimates[(taskIndex + sprintIndex * 3) % StoryPointEstimates.Length];
                task.StartDate = null;
                task.DueDate = taskIndex % 2 == 0 ? sprintEnd : null;
                task.Status = todoStatus;
            }
        }
    }

    // The active sprint starts on the Monday of last week, so it is 7 to 13 days old and dates counted from its
    // start would leave the overdue scenario to depend on the weekday. The first open tasks are due a few days
    // before today instead, which is always within the sprint, on or after the task's start, and far enough back
    // for the overdue check at 06:00 the next day to have run. The completed tasks are due the day after they
    // start, so their overdue check lands before the earliest completion SeedTimeline hands out (a third of at
    // least seven days in) and the flag it raises is resolved by that completion.
    private static DateOnly ActiveTaskDueDate(int taskIndex, DateOnly taskStart, DateOnly activeEnd, DateOnly today)
    {
        var openIndex = taskIndex - ActiveCompletedTaskCount;
        var isCompletedTask = openIndex < 0;
        var isOverdueOpenTask = openIndex is >= 0 and < ActiveOverdueOpenTaskCount;

        if (isCompletedTask)
        {
            return taskStart.AddDays(1);
        }

        if (isOverdueOpenTask)
        {
            return today.AddDays(openIndex - ActiveOverdueOpenTaskCount - 1);
        }

        var proposedDueDate = taskStart.AddDays(4);

        return proposedDueDate > activeEnd ? activeEnd : proposedDueDate;
    }

    private static Status FindStatus(SeedContext context, Project project, StatusCategory category)
    {
        return context.Statuses.First(status =>
            status.Workspace == project.Workspace &&
            status.EntityType == EntityType.Task &&
            status.Category == category);
    }

    private static void EnsureSprintNamesAreUnique(IReadOnlyCollection<Sprint> sprints)
    {
        var duplicate = sprints
            .GroupBy(sprint => $"{sprint.Workspace!.Slug}:{sprint.Name}", StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Sprint name '{duplicate.Key}' is duplicated in seed data");
        }
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        var daysSinceMonday = ((int)date.DayOfWeek + 6) % 7;

        return date.AddDays(-daysSinceMonday);
    }
}
