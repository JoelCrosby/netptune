namespace Netptune.Transfer.Requests;

public sealed record InspectImportSessionRequest
{
    public string? Delimiter { get; init; }

    public bool? HasHeaderRow { get; init; }

    public string? SelectedSheet { get; init; }
}
