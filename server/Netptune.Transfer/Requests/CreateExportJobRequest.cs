using Netptune.Transfer.Definitions;

namespace Netptune.Transfer.Requests;

public sealed record CreateExportJobRequest
{
    public required ExportDefinitionModel Definition { get; init; }

    public string? Name { get; init; }
}
