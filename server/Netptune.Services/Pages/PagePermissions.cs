using Netptune.Core.Authorization;
using Netptune.Core.Cache;
using Netptune.Core.Models.Pages;
using Netptune.Core.Services;
using Netptune.Core.Services.Pages;

namespace Netptune.Services.Pages;

public sealed class PagePermissions : IPagePermissions
{
    private readonly IWorkspacePermissionCache PermissionCache;
    private readonly IIdentityService Identity;

    public PagePermissions(IWorkspacePermissionCache permissionCache, IIdentityService identity)
    {
        PermissionCache = permissionCache;
        Identity = identity;
    }

    public async Task<PageArchiveRights> GetArchiveRights(string userId, string workspaceKey)
    {
        var permissions = await PermissionCache.GetUserPermissions(userId, workspaceKey);

        if (permissions is null)
        {
            return new PageArchiveRights(false, false);
        }

        var isAdministrator = permissions.Role is WorkspaceRole.Owner or WorkspaceRole.Admin;
        var memberCanArchiveAny = isAdministrator || permissions.Permissions.Contains(NetptunePermissions.Pages.DeleteAny);
        var memberCanArchiveOwn = permissions.Permissions.Contains(NetptunePermissions.Pages.Delete);
        var credentialAllowsAny = !Identity.IsRestrictedByCredential(NetptunePermissions.Pages.DeleteAny);
        var credentialAllowsOwn = !Identity.IsRestrictedByCredential(NetptunePermissions.Pages.Delete);
        var canArchiveAny = memberCanArchiveAny && credentialAllowsAny;
        var canArchiveOwn = memberCanArchiveOwn && credentialAllowsOwn;

        return new PageArchiveRights(canArchiveAny, canArchiveOwn);
    }
}
