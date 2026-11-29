using Netptune.Core.Authentication;
using Netptune.Core.Entities;

namespace Netptune.SeedData.Automations;

// Fixed ids keep the local API key and the automation principals stable across fresh seeds, so scripts and the
// netptune-api skill can run against localhost without a setup step. Local seed data only: the seeder never runs
// in the cluster.
public static class SeedServiceAccounts
{
    public const string AutomationBotName = "Automation bot";

    public const string CiIntegrationName = "CI integration";

    public const string CiCredentialName = "GitHub Actions deploy";

    public const string CiWorkspaceSlug = "acme-corp";

    public const int CiIntegrationNumber = 101;

    public static Guid CiCredentialId { get; } = Guid.Parse("c1a9e5ed-0000-4000-8000-000000000101");

    private static readonly byte[] CiCredentialSecret =
    [
        0x4e, 0x65, 0x74, 0x70, 0x74, 0x75, 0x6e, 0x65, 0x2d, 0x6c, 0x6f, 0x63, 0x61, 0x6c, 0x2d, 0x73,
        0x65, 0x65, 0x64, 0x2d, 0x63, 0x69, 0x2d, 0x6b, 0x65, 0x79, 0x2d, 0x30, 0x30, 0x30, 0x30, 0x31,
    ];

    public static ApiCredentialToken CiCredentialToken { get; } =
        ApiCredentialToken.FromSecret(CiCredentialId, CiCredentialSecret);

    public static string AutomationBotUserId(SeedContext context, Workspace workspace)
    {
        var accountNumber = AutomationBotNumber(context, workspace);

        return UserIdFor(accountNumber);
    }

    public static int AutomationBotNumber(SeedContext context, Workspace workspace)
    {
        return context.Workspaces.IndexOf(workspace) + 1;
    }

    public static string UserIdFor(int accountNumber) => $"5e7a1c00-0000-4000-8000-{accountNumber:D12}";

    public static Guid InternalNameIdFor(int accountNumber)
    {
        return Guid.Parse($"5e7a1c00-0000-4000-9000-{accountNumber:D12}");
    }
}
