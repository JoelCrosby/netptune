using Netptune.Transfer.Definitions;

namespace Netptune.Transfer.Requests;

public sealed record SaveExportDefinitionRequest
{
    public int? Id { get; init; }

    public required string Name { get; init; }

    public string? Description { get; init; }

    public bool IsShared { get; init; }

    public required ExportDefinitionModel Definition { get; init; }
}
