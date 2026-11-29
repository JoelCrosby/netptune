namespace Netptune.SeedData;

public sealed record SeedStep
{
    public static readonly SeedStep SavePoint = new();

    public Type? SeederType { get; private init; }

    public bool NeedsStorage { get; private init; }

    public bool IsSavePoint => SeederType is null;

    public static SeedStep Seed<TSeeder>() where TSeeder : ISeeder
    {
        return new SeedStep { SeederType = typeof(TSeeder) };
    }

    public static SeedStep SeedWithStorage<TSeeder>() where TSeeder : ISeeder
    {
        return new SeedStep { SeederType = typeof(TSeeder), NeedsStorage = true };
    }
}
