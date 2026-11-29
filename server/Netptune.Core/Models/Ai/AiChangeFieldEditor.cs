namespace Netptune.Core.Models.Ai;

public sealed record AiChangeFieldEditor
{
    public required AiChangeEditorKind Kind { get; init; }

    public bool IsClearable { get; init; }

    public int? ProjectId { get; init; }
}
