namespace Netptune.Core.Models.Files;

public sealed record TaskFileUpload
{
    public required Stream Content { get; init; }

    public required string FileName { get; init; }

    public required string ContentType { get; init; }

    public required long Length { get; init; }
}
