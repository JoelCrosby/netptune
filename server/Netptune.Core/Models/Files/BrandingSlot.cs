namespace Netptune.Core.Models.Files;

// The four branding slots live in three different jsonb documents. Resolving them to a common
// read/assign pair keeps the upload and remove handlers free of per-target branching.
public sealed record BrandingSlot
{
    public required string? CurrentFileId { get; init; }

    // Writes the single key rather than the whole document, so uploading a logo and a background
    // together cannot leave one of them overwritten by the other's stale copy of the meta.
    public required Func<string?, CancellationToken, Task> Assign { get; init; }
}
