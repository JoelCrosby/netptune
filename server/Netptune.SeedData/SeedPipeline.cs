using Netptune.Data.Contexts;

namespace Netptune.SeedData;

public sealed class SeedPipeline
{
    private readonly Dictionary<Type, ISeeder> SeedersByType;

    public SeedPipeline(IEnumerable<ISeeder> seeders)
    {
        SeedersByType = seeders.ToDictionary(seeder => seeder.GetType());

        EnsureMatchesPlan();
    }

    public async Task RunAsync(
        IReadOnlyList<SeedStep> steps,
        DataContext dbContext,
        SeedContext context,
        SeedSave save,
        CancellationToken ct)
    {
        foreach (var step in steps)
        {
            if (step.IsSavePoint)
            {
                await save(ct);

                continue;
            }

            var isRegistered = SeedersByType.TryGetValue(step.SeederType!, out var seeder);

            if (!isRegistered)
            {
                continue;
            }

            await seeder!.SeedAsync(dbContext, context, ct);
        }
    }

    private void EnsureMatchesPlan()
    {
        var plannedSteps = SeedPlan.AllSteps.Where(step => !step.IsSavePoint).ToList();
        var plannedTypes = plannedSteps.Select(step => step.SeederType!).ToHashSet();
        var unplanned = SeedersByType.Keys
            .Where(type => !plannedTypes.Contains(type))
            .Select(type => type.Name)
            .ToList();
        var missing = plannedSteps
            .Where(step => !step.NeedsStorage && !SeedersByType.ContainsKey(step.SeederType!))
            .Select(step => step.SeederType!.Name)
            .ToList();

        if (unplanned.Count > 0)
        {
            var unplannedNames = string.Join(", ", unplanned);

            throw new InvalidOperationException($"Seeders missing from SeedPlan: {unplannedNames}.");
        }

        if (missing.Count > 0)
        {
            var missingNames = string.Join(", ", missing);

            throw new InvalidOperationException($"Planned seeders that are not registered: {missingNames}.");
        }
    }
}
