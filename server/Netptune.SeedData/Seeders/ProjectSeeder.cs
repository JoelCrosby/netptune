using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Meta;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class ProjectSeeder : ISeeder
{
    private sealed record ProjectSeed
    {
        public required string Name { get; init; }

        public required string Key { get; init; }

        public required string WorkspaceSlug { get; init; }

        public required string Description { get; init; }

        public required string Color { get; init; }

        public string? RepositoryUrl { get; init; }
    }

    private static readonly ProjectSeed[] Data =
    [
        new ProjectSeed
        {
            Name = "Platform API",
            Key = "PAT",
            WorkspaceSlug = "acme-corp",
            Description = "REST and GraphQL APIs powering the Acme Corp platform",
            Color = "blue",
            RepositoryUrl = "https://github.com/acme-corp/platform-api",
        },
        new ProjectSeed
        {
            Name = "Mobile App",
            Key = "MOB",
            WorkspaceSlug = "acme-corp",
            Description = "iOS and Android client for the Acme Corp platform",
            Color = "indigo",
            RepositoryUrl = "https://github.com/acme-corp/mobile-app",
        },
        new ProjectSeed
        {
            Name = "Dashboard",
            Key = "DSH",
            WorkspaceSlug = "startup-hub",
            Description = "Analytics and reporting dashboard for key product metrics",
            Color = "emerald",
            RepositoryUrl = "https://dev.azure.com/startup-hub/product/_git/dashboard",
        },
        new ProjectSeed
        {
            Name = "Marketing Site",
            Key = "MKT",
            WorkspaceSlug = "startup-hub",
            Description = "Public-facing marketing site and SEO-optimised landing pages",
            Color = "teal",
        },
        new ProjectSeed
        {
            Name = "CLI Tools",
            Key = "CLI",
            WorkspaceSlug = "open-source",
            Description = "Developer CLI tools for scaffolding and workspace management",
            Color = "amber",
            RepositoryUrl = "https://github.com/open-source-tools/cli",
        },
        new ProjectSeed
        {
            Name = "Component Library",
            Key = "CMP",
            WorkspaceSlug = "open-source",
            Description = "Shared UI component library with accessibility-first design",
            Color = "orange",
            RepositoryUrl = "https://github.com/open-source-tools/components",
        },
        new ProjectSeed
        {
            Name = "Infrastructure",
            Key = "INF",
            WorkspaceSlug = "devops-platform",
            Description = "Kubernetes clusters, Terraform modules, and cloud configuration",
            Color = "violet",
            RepositoryUrl = "https://gitlab.com/devops-platform/infrastructure",
        },
        new ProjectSeed
        {
            Name = "Monitoring",
            Key = "MON",
            WorkspaceSlug = "devops-platform",
            Description = "Observability stack: metrics, tracing, alerting, and dashboards",
            Color = "pink",
            RepositoryUrl = "https://gitlab.com/devops-platform/observability",
        },
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        context.Projects.AddRange(Data.Select((p, i) =>
        {
            var workspace = context.Workspaces.First(w => w.Slug == p.WorkspaceSlug);
            var contributors = context.ContributorsFor(workspace);

            return new Project
            {
                Name = p.Name,
                Key = p.Key,
                Description = p.Description,
                RepositoryUrl = p.RepositoryUrl,
                MetaInfo = new ProjectMeta { Color = p.Color },
                Owner = contributors[i % contributors.Count],
                Workspace = workspace,
                DefaultStatus = context.Statuses.First(status =>
                    status.Workspace!.Slug == p.WorkspaceSlug &&
                    status.EntityType == EntityType.Task &&
                    status.Key == "new"),
            };
        }));

        await dbContext.Projects.AddRangeAsync(context.Projects, ct);
    }
}
