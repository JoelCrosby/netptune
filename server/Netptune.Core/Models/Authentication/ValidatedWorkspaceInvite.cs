namespace Netptune.Core.Models.Authentication;

public class ValidatedWorkspaceInvite
{
    public string Email { get; init; } = null!;

    public int WorkspaceId { get; init; }

    public string Code { get; init; } = null!;
}
