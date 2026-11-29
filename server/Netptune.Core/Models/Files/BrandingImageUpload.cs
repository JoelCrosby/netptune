using Netptune.Core.Enums;

namespace Netptune.Core.Models.Files;

public sealed record BrandingImageUpload
{
    public required BrandingImageTarget Target { get; init; }

    public required Stream Content { get; init; }

    public required string FileName { get; init; }

    public required string ContentType { get; init; }

    public required long Length { get; init; }

    public int? TargetId { get; init; }
}
