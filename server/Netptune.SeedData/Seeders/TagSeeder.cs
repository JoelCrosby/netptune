using Netptune.Core.Entities;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class TagSeeder : ISeeder
{
    private static readonly string[] Names =
    [
        "Backend", "Frontend", "Mobile", "Infrastructure", "Security",
        "Performance", "Accessibility", "Testing", "Documentation", "Bug",
        "Feature", "Tech-Debt", "Breaking-Change", "Urgent",
    ];

    public static readonly string[] PageTagNames = ["Runbook", "Decision", "Onboarding"];

    public const string TriageTagName = "Needs-Triage";

    public static readonly string[] NotSeededOnTasks = [.. PageTagNames, TriageTagName];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        context.Tags.AddRange(
            context.Workspaces.SelectMany(workspace =>
            {
                var workspaceUsers = context.ContributorsFor(workspace);

                return Names.Concat(NotSeededOnTasks).Select((name, i) => new Tag
                {
                    Name = name,
                    Owner = workspaceUsers[i % workspaceUsers.Count],
                    Workspace = workspace,
                });
            })
        );

        await dbContext.Tags.AddRangeAsync(context.Tags, ct);
    }
}
