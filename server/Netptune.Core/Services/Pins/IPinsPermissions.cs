using Netptune.Core.Enums;
using Netptune.Core.Models.Pins;

namespace Netptune.Core.Services.Pins;

public interface IPinsPermissions
{
    Task<PinWriteRights> GetWriteRights(string? userId, string? workspaceKey);

    Task<bool> CanWrite(string? userId, string? workspaceKey, TaskPinScope scope);
}
