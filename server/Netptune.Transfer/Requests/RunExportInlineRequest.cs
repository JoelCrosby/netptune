using Netptune.Transfer.Definitions;

namespace Netptune.Transfer.Requests;

public sealed record RunExportInlineRequest
{
    public required ExportDefinitionModel Definition { get; init; }
}
