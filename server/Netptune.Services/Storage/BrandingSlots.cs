using Netptune.Core.Enums;
using Netptune.Core.Models.Files;
using Netptune.Core.Services.Storage;
using Netptune.Core.Storage;
using Netptune.Core.UnitOfWork;

namespace Netptune.Services.Storage;

public sealed class BrandingSlots : IBrandingSlots
{
    private readonly INetptuneUnitOfWork UnitOfWork;

    public BrandingSlots(INetptuneUnitOfWork unitOfWork)
    {
        UnitOfWork = unitOfWork;
    }

    public async Task<BrandingSlot?> Resolve(
        BrandingImageTarget target,
        int? targetId,
        int workspaceId,
        CancellationToken cancellationToken)
    {
        switch (target)
        {
            case BrandingImageTarget.WorkspaceLogo:
                return await ResolveWorkspace(workspaceId, cancellationToken);

            case BrandingImageTarget.ProjectLogo:
                return await ResolveProject(targetId, workspaceId, cancellationToken);

            case BrandingImageTarget.BoardLogo:
            case BrandingImageTarget.BoardBackground:
                return await ResolveBoard(target, targetId, workspaceId, cancellationToken);

            default:
                return null;
        }
    }

    private async Task<BrandingSlot?> ResolveWorkspace(int workspaceId, CancellationToken cancellationToken)
    {
        var workspace = await UnitOfWork.Workspaces.GetAsync(workspaceId, isReadonly: true, cancellationToken);

        if (workspace is null)
        {
            return null;
        }

        return new BrandingSlot
        {
            CurrentFileId = workspace.MetaInfo?.LogoFileId,
            Assign = (fileId, token) => UnitOfWork.Workspaces.SetBrandingFile(workspaceId, BrandingMetaKeys.Logo, fileId, token),
        };
    }

    private async Task<BrandingSlot?> ResolveProject(
        int? targetId,
        int workspaceId,
        CancellationToken cancellationToken)
    {
        if (targetId is not { } projectId)
        {
            return null;
        }

        var project = await UnitOfWork.Projects.GetInWorkspace(projectId, workspaceId, isReadonly: true, cancellationToken);

        if (project is null)
        {
            return null;
        }

        return new BrandingSlot
        {
            CurrentFileId = project.MetaInfo?.LogoFileId,
            Assign = (fileId, token) => UnitOfWork.Projects.SetBrandingFile(projectId, workspaceId, BrandingMetaKeys.Logo, fileId, token),
        };
    }

    private async Task<BrandingSlot?> ResolveBoard(
        BrandingImageTarget target,
        int? targetId,
        int workspaceId,
        CancellationToken cancellationToken)
    {
        if (targetId is not { } boardId)
        {
            return null;
        }

        var board = await UnitOfWork.Boards.GetInWorkspace(boardId, workspaceId, isReadonly: true, cancellationToken);

        if (board is null)
        {
            return null;
        }

        var isBackground = target is BrandingImageTarget.BoardBackground;
        var metaKey = isBackground ? BrandingMetaKeys.Background : BrandingMetaKeys.Logo;
        var currentFileId = isBackground ? board.MetaInfo?.BackgroundFileId : board.MetaInfo?.LogoFileId;

        return new BrandingSlot
        {
            CurrentFileId = currentFileId,
            Assign = (fileId, token) => UnitOfWork.Boards.SetBrandingFile(boardId, workspaceId, metaKey, fileId, token),
        };
    }
}
