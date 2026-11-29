using Netptune.Core.Entities;

namespace Netptune.Core.Models.Pages;

public sealed record PageVersionSnapshot
{
    public int PageId { get; init; }

    public int Revision { get; init; }

    public required string Title { get; init; }

    public string? Body { get; init; }

    public required string UserId { get; init; }

    public int? RestoredFromVersionId { get; init; }

    public PageVersion ToVersion(DateTime now)
    {
        return new PageVersion
        {
            PageId = PageId,
            Revision = Revision,
            Title = Title,
            Body = Body,
            CreatedAt = now,
            CreatedByUserId = UserId,
            RestoredFromVersionId = RestoredFromVersionId,
        };
    }
}
