using Netptune.Core.Models.Pages;

namespace Netptune.Core.Services.Pages;

public interface IPagePermissions
{
    Task<PageArchiveRights> GetArchiveRights(string userId, string workspaceKey);
}
