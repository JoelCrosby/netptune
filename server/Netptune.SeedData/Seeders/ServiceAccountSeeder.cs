using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Services.Automations;
using Netptune.Data.Contexts;
using Netptune.SeedData.Automations;

namespace Netptune.SeedData.Seeders;

// Each workspace gets an "Automation bot" holding what its rules need, plus a fixed local API key on the Acme
// "CI integration" account. Service accounts stay out of WorkspaceUsers so seeders choosing people never pick one.
public sealed class ServiceAccountSeeder : ISeeder
{
    private static readonly string[] BotBaselinePermissions =
    [
        NetptunePermissions.Tasks.Read,
        NetptunePermissions.Comments.Read,
        NetptunePermissions.Projects.Read,
        NetptunePermissions.Boards.Read,
    ];

    private static readonly string[] CiPermissions =
    [
        NetptunePermissions.Workspace.Read,
        NetptunePermissions.Members.Read,
        NetptunePermissions.Projects.Read,
        NetptunePermissions.Boards.Read,
        NetptunePermissions.BoardGroups.Read,
        NetptunePermissions.Statuses.Read,
        NetptunePermissions.Tags.Read,
        NetptunePermissions.Tags.Assign,
        NetptunePermissions.Sprints.Read,
        NetptunePermissions.Tasks.Read,
        NetptunePermissions.Tasks.Create,
        NetptunePermissions.Tasks.Update,
        NetptunePermissions.Tasks.Move,
        NetptunePermissions.Comments.Read,
        NetptunePermissions.Comments.Create,
        NetptunePermissions.Pages.Read,
    ];

    private sealed record AccountSeed
    {
        public required Workspace Workspace { get; init; }

        public required int Number { get; init; }

        public required string Name { get; init; }

        public required string Description { get; init; }

        public required List<string> Permissions { get; init; }

        public required List<AppUser> Owners { get; init; }

        public required DateTime CreatedAt { get; init; }
    }

    private readonly IAutomationActionRegistry ActionRegistry;
    private readonly ILogger<ServiceAccountSeeder> Logger;

    public ServiceAccountSeeder(IAutomationActionRegistry actionRegistry, ILogger<ServiceAccountSeeder> logger)
    {
        ActionRegistry = actionRegistry;
        Logger = logger;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var loginUser = context.Users[0];
        var ruleSeeds = AutomationRuleCatalog.Build(context);
        var botSeeds = context.Workspaces.Select(workspace => BotSeed(context, workspace, ruleSeeds, loginUser));
        var ciSeed = CiSeed(context, loginUser);
        List<AccountSeed> seeds = [.. botSeeds, ciSeed];

        foreach (var seed in seeds)
        {
            AddAccount(context, seed, loginUser);
        }

        var ciAccount = context.ServiceAccountNamed(ciSeed.Workspace, SeedServiceAccounts.CiIntegrationName);
        var credential = CreateCredential(context, ciAccount, loginUser);

        context.ApiCredentials.Add(credential);

        await dbContext.Users.AddRangeAsync(context.ServiceAccountUsers, ct);
        await dbContext.ServiceAccounts.AddRangeAsync(context.ServiceAccounts, ct);
        await dbContext.WorkspaceAppUsers.AddRangeAsync(context.ServiceAccountMembers, ct);
        await dbContext.ServiceAccountOwners.AddRangeAsync(context.ServiceAccountOwners, ct);
        await dbContext.ApiCredentials.AddRangeAsync(context.ApiCredentials, ct);

        Logger.LogInformation(
            "Local API key for {Workspace} service account '{Account}' (expires {ExpiresAt:yyyy-MM-dd}): Authorization: ApiKey {Token}",
            ciSeed.Workspace.Slug,
            SeedServiceAccounts.CiIntegrationName,
            credential.ExpiresAt,
            SeedServiceAccounts.CiCredentialToken.Token);
    }

    private AccountSeed BotSeed(
        SeedContext context,
        Workspace workspace,
        List<AutomationRuleSeed> ruleSeeds,
        AppUser loginUser)
    {
        var workspaceRequests = ruleSeeds
            .Where(seed => seed.Workspace == workspace)
            .SelectMany(seed => seed.Request.Actions);
        var requiredPermissions = AutomationPermissionPolicy.GetRequiredPermissions(workspaceRequests, ActionRegistry);
        var permissions = BotBaselinePermissions
            .Concat(requiredPermissions)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        return new AccountSeed
        {
            Workspace = workspace,
            Number = SeedServiceAccounts.AutomationBotNumber(context, workspace),
            Name = SeedServiceAccounts.AutomationBotName,
            Description = "Runs this workspace's automation rules.",
            Permissions = permissions,
            Owners = [loginUser],
            CreatedAt = context.Now.AddDays(-75),
        };
    }

    private static AccountSeed CiSeed(SeedContext context, AppUser loginUser)
    {
        var workspace = context.WorkspaceBySlug(SeedServiceAccounts.CiWorkspaceSlug);
        var admin = context.MemberWithRole(workspace, WorkspaceRole.Admin);

        return new AccountSeed
        {
            Workspace = workspace,
            Number = SeedServiceAccounts.CiIntegrationNumber,
            Name = SeedServiceAccounts.CiIntegrationName,
            Description = "Used by the deploy pipeline to update tasks and post release comments.",
            Permissions = CiPermissions.Order(StringComparer.Ordinal).ToList(),
            Owners = [loginUser, admin],
            CreatedAt = context.Now.AddDays(-20),
        };
    }

    private static void AddAccount(SeedContext context, AccountSeed seed, AppUser loginUser)
    {
        var userId = SeedServiceAccounts.UserIdFor(seed.Number);
        var internalName = $"svc-{seed.Workspace.Id}-{SeedServiceAccounts.InternalNameIdFor(seed.Number):N}";
        var email = $"{internalName}@service.netptune.invalid";
        var user = new AppUser
        {
            Id = userId,
            UserType = AppUserType.ServiceAccount,
            Firstname = seed.Name,
            Lastname = string.Empty,
            UserName = internalName,
            NormalizedUserName = internalName.ToUpperInvariant(),
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            EmailConfirmed = true,
            LockoutEnabled = true,
            SecurityStamp = userId,
        };
        var account = new ServiceAccount
        {
            UserId = userId,
            User = user,
            WorkspaceId = seed.Workspace.Id,
            Workspace = seed.Workspace,
            Description = seed.Description,
            CreatedByUserId = loginUser.Id,
            CreatedAt = seed.CreatedAt,
        };

        context.ServiceAccountUsers.Add(user);
        context.ServiceAccounts.Add(account);
        context.ServiceAccountMembers.Add(new WorkspaceAppUser
        {
            User = user,
            Workspace = seed.Workspace,
            Role = WorkspaceRole.Member,
            Permissions = seed.Permissions,
        });
        var owners = seed.Owners.Select(owner => new ServiceAccountOwner
        {
            ServiceAccount = account,
            UserId = owner.Id,
            CreatedAt = seed.CreatedAt,
        });

        context.ServiceAccountOwners.AddRange(owners);
    }

    private static ApiCredential CreateCredential(SeedContext context, ServiceAccount account, AppUser loginUser)
    {
        var token = SeedServiceAccounts.CiCredentialToken;
        var membership = context.MembershipOf(account);
        var createdAt = context.Now.AddMinutes(-30);

        return new ApiCredential
        {
            Id = SeedServiceAccounts.CiCredentialId,
            ServiceAccount = account,
            Name = SeedServiceAccounts.CiCredentialName,
            TokenPrefix = token.Prefix,
            SecretHash = token.SecretHash,
            Scopes = membership.Permissions.Order(StringComparer.Ordinal).ToList(),
            CreatedAt = createdAt,
            CreatedByUserId = loginUser.Id,
            ExpiresAt = createdAt.AddDays(365),
        };
    }
}
