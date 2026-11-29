namespace Netptune.Transfer.Mapping;

public sealed record ImproveImportMappingResult
{
    public required ImportMappingModel Mapping { get; init; }

    public int DiscardedBindings { get; init; }

    public IReadOnlyList<string> DiscardReasons { get; init; } = [];

    public string? Notes { get; init; }

    public bool UsedDataSampling { get; init; }
}
