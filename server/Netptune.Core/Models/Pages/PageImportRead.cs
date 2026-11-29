namespace Netptune.Core.Models.Pages;

public sealed record PageImportRead
{
    public List<PageImportFile> Files { get; init; } = [];

    public List<string> Skipped { get; init; } = [];

    public string? Error { get; init; }
}
