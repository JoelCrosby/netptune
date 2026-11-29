using Netptune.Core.Authorization;
using Netptune.Core.Cache;
using Netptune.Core.Enums;
using Netptune.Core.Models;
using Netptune.Core.Models.Pins;
using Netptune.Core.Services.Pins;

namespace Netptune.Services.Pins;

public sealed class PinsPermissions : IPinsPermissions
{
    private readonly IWorkspacePermissionCache PermissionCache;

    public PinsPermissions(IWorkspacePermissionCache permissionCache)
    {
        PermissionCache = permissionCache;
    }

    public async Task<PinWriteRights> GetWriteRights(string? userId, string? workspaceKey)
    {
        if (userId is null)
        {
            return PinWriteRights.None;
        }

        var permissions = await PermissionCache.GetUserPermissions(userId, workspaceKey);

        return new PinWriteRights
        {
            Board = Allows(permissions, TaskPinScope.Board),
            Project = Allows(permissions, TaskPinScope.Project),
            Workspace = Allows(permissions, TaskPinScope.Workspace),
        };
    }

    public async Task<bool> CanWrite(string? userId, string? workspaceKey, TaskPinScope scope)
    {
        if (userId is null)
        {
            return false;
        }

        if (scope == TaskPinScope.User)
        {
            return true;
        }

        var permissions = await PermissionCache.GetUserPermissions(userId, workspaceKey);

        return Allows(permissions, scope);
    }

    private static bool Allows(UserPermissions? permissions, TaskPinScope scope)
    {
        if (permissions is null)
        {
            return false;
        }

        if (permissions.Role is WorkspaceRole.Owner or WorkspaceRole.Admin)
        {
            return true;
        }

        var required = RequiredPermission(scope);

        if (required is null)
        {
            return true;
        }

        return permissions.Permissions.Contains(required);
    }

    private static string? RequiredPermission(TaskPinScope scope) => scope switch
    {
        TaskPinScope.Board => NetptunePermissions.Boards.Update,
        TaskPinScope.Project => NetptunePermissions.Projects.Update,
        TaskPinScope.Workspace => NetptunePermissions.Tasks.PinWorkspace,
        _ => null,
    };
}
