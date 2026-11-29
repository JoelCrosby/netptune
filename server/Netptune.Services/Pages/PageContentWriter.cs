using Netptune.Core.Models.Pages;
using Netptune.Core.Services.Pages;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Pages;

public sealed class PageContentWriter : IPageContentWriter
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IPageVersionRecorder VersionRecorder;

    public PageContentWriter(INetptuneUnitOfWork unitOfWork, IPageVersionRecorder versionRecorder)
    {
        UnitOfWork = unitOfWork;
        VersionRecorder = versionRecorder;
    }

    public Task<bool> TryWrite(PageContentUpdate update, CancellationToken cancellationToken)
    {
        return UnitOfWork.Transaction(async () =>
        {
            var saved = await UnitOfWork.Pages.TrySaveContent(update, cancellationToken);

            if (!saved)
            {
                return false;
            }

            var snapshot = new PageVersionSnapshot
            {
                PageId = update.PageId,
                Revision = update.ExpectedRevision + 1,
                Title = update.Title,
                Body = update.Body,
                UserId = update.UserId,
                RestoredFromVersionId = update.RestoredFromVersionId,
            };

            await VersionRecorder.Record(snapshot, cancellationToken);
            await PageLinkRebuilder.Rebuild(UnitOfWork, update, cancellationToken);
            await UnitOfWork.CompleteAsync(cancellationToken);

            return true;
        });
    }
}
