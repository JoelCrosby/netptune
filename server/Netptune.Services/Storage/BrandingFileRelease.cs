using Netptune.Core.Entities;
using Netptune.Core.Services;
using Netptune.Core.Services.Storage;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Storage;

public sealed class BrandingFileRelease : IBrandingFileRelease
{
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IStorageService Storage;

    public BrandingFileRelease(INetptuneUnitOfWork unitOfWork, IStorageService storage)
    {
        UnitOfWork = unitOfWork;
        Storage = storage;
    }

    public async Task Release(WorkspaceFile file, string userId, CancellationToken cancellationToken)
    {
        var released = await UnitOfWork.Transaction(async () =>
        {
            var marked = await UnitOfWork.WorkspaceFiles.TryMarkQuotaReleased(file.Id, userId, cancellationToken);

            if (!marked)
            {
                return false;
            }

            await UnitOfWork.Workspaces.ReleaseStorage(file.WorkspaceId, file.SizeBytes, cancellationToken);

            return true;
        });

        if (!released)
        {
            return;
        }

        try
        {
            await Storage.DeleteFileAsync(file.StorageKey, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The reconciliation job retries physical deletion.
        }
    }
}
