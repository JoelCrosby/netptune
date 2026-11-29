using Netptune.Core.Models.Pages;
using Netptune.Core.Services.Pages;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Pages;

public sealed class PageVersionRecorder : IPageVersionRecorder
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public PageVersionRecorder(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    // Stages the version on the unit of work; the caller's CompleteAsync writes it.
    public async Task Record(PageVersionSnapshot snapshot, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var latest = await UnitOfWork.PageVersions.GetLatest(snapshot.PageId, cancellationToken);
        var isRestore = snapshot.RestoredFromVersionId.HasValue;
        var coalesce = !isRestore && PageVersionPolicy.ShouldCoalesce(latest, snapshot.UserId, now);

        if (coalesce)
        {
            latest!.Revision = snapshot.Revision;
            latest.Title = snapshot.Title;
            latest.Body = snapshot.Body;
            latest.UpdatedAt = now;

            return;
        }

        var version = snapshot.ToVersion(now);

        await UnitOfWork.PageVersions.AddAsync(version, cancellationToken);
    }
}
