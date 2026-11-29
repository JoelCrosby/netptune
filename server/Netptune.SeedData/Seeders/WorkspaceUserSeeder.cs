using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class WorkspaceUserSeeder : ISeeder
{
    private static readonly (string WorkspaceSlug, string Email)[] ExcludedMembers =
    [
        ("devops-platform", "finn.larsson@acme.corp"),
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        foreach (var (workspace, workspaceIndex) in context.Workspaces.Select((workspace, index) => (workspace, index)))
        {
            var members = context.Users.Where(user => !IsExcluded(workspace, user)).ToList();
            var nonOwners = members.Where(user => workspace.Owner != user).ToList();
            var admin = nonOwners[workspaceIndex % nonOwners.Count];
            var viewer = nonOwners[(workspaceIndex + 3) % nonOwners.Count];

            var memberships = members.Select(user =>
            {
                var role = RoleFor(workspace, user, admin, viewer);
                var permissions = WorkspaceRolePermissions.GetDefaultPermissions(role).ToList();

                return new WorkspaceAppUser
                {
                    User = user,
                    Workspace = workspace,
                    Role = role,
                    Permissions = permissions,
                };
            });

            context.WorkspaceUsers.AddRange(memberships);
        }

        await dbContext.WorkspaceAppUsers.AddRangeAsync(context.WorkspaceUsers, ct);
    }

    private static bool IsExcluded(Workspace workspace, AppUser user)
    {
        return ExcludedMembers.Contains((workspace.Slug, user.Email!));
    }

    private static WorkspaceRole RoleFor(Workspace workspace, AppUser user, AppUser admin, AppUser viewer)
    {
        if (workspace.Owner == user)
        {
            return WorkspaceRole.Owner;
        }

        if (user == admin)
        {
            return WorkspaceRole.Admin;
        }

        return user == viewer ? WorkspaceRole.Viewer : WorkspaceRole.Member;
    }
}
