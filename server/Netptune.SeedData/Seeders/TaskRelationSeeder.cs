using Netptune.Core.Entities;
using Netptune.Core.Relations;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class TaskRelationSeeder : ISeeder
{
    private const string ParentOf = "parent-of";
    private const string Blocks = "blocks";
    private const string RelatesTo = "relates-to";
    private const string Duplicates = "duplicates";

    private sealed record RelationSeed(string TypeKey, string Source, string Target);

    private static readonly Dictionary<string, RelationSeed[]> DataByWorkspace = new()
    {
        ["acme-corp"] =
        [
            new(ParentOf, "PAT-23", "PAT-3"),
            new(ParentOf, "PAT-23", "PAT-21"),
            new(ParentOf, "PAT-23", "PAT-30"),
            new(Blocks, "PAT-9", "PAT-12"),
            new(Blocks, "PAT-12", "PAT-16"),
            new(Blocks, "PAT-10", "PAT-14"),
            new(Blocks, "PAT-15", "PAT-18"),
            new(Blocks, "MOB-9", "MOB-12"),
            new(Blocks, "MOB-12", "MOB-16"),
            new(Blocks, "MOB-10", "MOB-14"),
            new(Blocks, "MOB-11", "MOB-17"),
            new(Blocks, "PAT-11", "MOB-13"),
            new(RelatesTo, "PAT-29", "PAT-2"),
            new(RelatesTo, "PAT-33", "PAT-18"),
            new(RelatesTo, "PAT-21", "PAT-10"),
            new(RelatesTo, "PAT-24", "PAT-31"),
            new(RelatesTo, "PAT-26", "PAT-35"),
            new(RelatesTo, "MOB-29", "MOB-14"),
            new(RelatesTo, "MOB-35", "MOB-18"),
            new(RelatesTo, "MOB-31", "MOB-20"),
            new(RelatesTo, "MOB-22", "MOB-28"),
            new(RelatesTo, "PAT-26", "MOB-36"),
            new(RelatesTo, "MOB-24", "PAT-3"),
            new(Duplicates, "PAT-34", "PAT-17"),
        ],
        ["startup-hub"] =
        [
            new(ParentOf, "DSH-28", "DSH-4"),
            new(ParentOf, "DSH-28", "DSH-27"),
            new(ParentOf, "DSH-28", "DSH-15"),
            new(Blocks, "DSH-9", "DSH-12"),
            new(Blocks, "DSH-12", "DSH-16"),
            new(Blocks, "DSH-10", "DSH-14"),
            new(Blocks, "DSH-15", "DSH-18"),
            new(Blocks, "MKT-9", "MKT-12"),
            new(Blocks, "MKT-12", "MKT-16"),
            new(Blocks, "MKT-10", "MKT-14"),
            new(Blocks, "MKT-11", "MKT-17"),
            new(Blocks, "DSH-11", "MKT-13"),
            new(RelatesTo, "DSH-25", "DSH-11"),
            new(RelatesTo, "DSH-18", "DSH-2"),
            new(RelatesTo, "DSH-24", "DSH-19"),
            new(RelatesTo, "DSH-30", "DSH-34"),
            new(RelatesTo, "DSH-35", "DSH-23"),
            new(RelatesTo, "MKT-34", "MKT-19"),
            new(RelatesTo, "MKT-27", "MKT-10"),
            new(RelatesTo, "MKT-30", "MKT-21"),
            new(RelatesTo, "MKT-33", "MKT-26"),
            new(RelatesTo, "DSH-20", "MKT-20"),
            new(RelatesTo, "MKT-22", "DSH-29"),
            new(Duplicates, "MKT-24", "MKT-15"),
        ],
        ["open-source"] =
        [
            new(ParentOf, "CLI-26", "CLI-5"),
            new(ParentOf, "CLI-26", "CLI-25"),
            new(ParentOf, "CLI-26", "CLI-33"),
            new(Blocks, "CLI-9", "CLI-12"),
            new(Blocks, "CLI-12", "CLI-16"),
            new(Blocks, "CLI-10", "CLI-14"),
            new(Blocks, "CLI-11", "CLI-17"),
            new(Blocks, "CMP-9", "CMP-12"),
            new(Blocks, "CMP-12", "CMP-16"),
            new(Blocks, "CMP-10", "CMP-14"),
            new(Blocks, "CMP-15", "CMP-18"),
            new(Blocks, "CLI-15", "CMP-13"),
            new(RelatesTo, "CLI-32", "CLI-8"),
            new(RelatesTo, "CLI-36", "CLI-1"),
            new(RelatesTo, "CLI-35", "CLI-30"),
            new(RelatesTo, "CLI-27", "CLI-20"),
            new(RelatesTo, "CLI-34", "CLI-19"),
            new(RelatesTo, "CMP-28", "CMP-5"),
            new(RelatesTo, "CMP-16", "CMP-2"),
            new(RelatesTo, "CMP-25", "CMP-22"),
            new(RelatesTo, "CMP-31", "CMP-24"),
            new(RelatesTo, "CLI-18", "CMP-17"),
            new(RelatesTo, "CMP-32", "CLI-13"),
            new(Duplicates, "CLI-23", "CLI-8"),
        ],
        ["devops-platform"] =
        [
            new(ParentOf, "INF-24", "INF-6"),
            new(ParentOf, "INF-24", "INF-23"),
            new(ParentOf, "MON-23", "MON-21"),
            new(Blocks, "INF-9", "INF-12"),
            new(Blocks, "INF-12", "INF-16"),
            new(Blocks, "INF-10", "INF-14"),
            new(Blocks, "INF-11", "INF-17"),
            new(Blocks, "MON-9", "MON-12"),
            new(Blocks, "MON-12", "MON-16"),
            new(Blocks, "MON-10", "MON-14"),
            new(Blocks, "MON-11", "MON-17"),
            new(Blocks, "INF-15", "MON-13"),
            new(RelatesTo, "INF-18", "INF-16"),
            new(RelatesTo, "INF-33", "INF-19"),
            new(RelatesTo, "INF-29", "INF-21"),
            new(RelatesTo, "INF-30", "INF-31"),
            new(RelatesTo, "INF-26", "INF-32"),
            new(RelatesTo, "MON-33", "MON-6"),
            new(RelatesTo, "MON-19", "MON-5"),
            new(RelatesTo, "MON-31", "MON-4"),
            new(RelatesTo, "MON-29", "MON-36"),
            new(RelatesTo, "MON-17", "INF-23"),
            new(RelatesTo, "MON-22", "INF-25"),
            new(Duplicates, "MON-34", "MON-8"),
        ],
    };

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        foreach (var (slug, seeds) in DataByWorkspace)
        {
            var workspace = context.WorkspaceBySlug(slug);

            context.TaskRelations.AddRange(seeds.Select(seed => CreateRelation(context, workspace, seed)));
        }

        await dbContext.ProjectTaskRelations.AddRangeAsync(context.TaskRelations, ct);
    }

    private static ProjectTaskRelation CreateRelation(SeedContext context, Workspace workspace, RelationSeed seed)
    {
        var source = context.TaskBySystemId(workspace, seed.Source);
        var target = context.TaskBySystemId(workspace, seed.Target);
        var relationType = context.RelationTypes
            .Single(type => type.Workspace == workspace && type.Key == seed.TypeKey);
        var (sourceId, targetId) = RelationTypeRules.Orient(relationType.Category, source.Id, target.Id);

        return new ProjectTaskRelation
        {
            WorkspaceId = workspace.Id,
            RelationTypeId = relationType.Id,
            SourceTaskId = sourceId,
            TargetTaskId = targetId,
        };
    }
}
