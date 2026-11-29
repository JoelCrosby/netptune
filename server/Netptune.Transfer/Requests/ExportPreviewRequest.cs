using Netptune.Transfer.Definitions;

namespace Netptune.Transfer.Requests;

public sealed record ExportPreviewRequest
{
    public required ExportDefinitionModel Definition { get; init; }
}
