using Netptune.Core.Entities;
using Netptune.Core.Models.Workspaces;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class WorkspaceInviteSeeder : ISeeder
{
    // Lets /auth/accept-invite be tried locally without sending an email. Local seed data only.
    public const string KnownInviteCode = "5eedc0de0000000000000000a11ce001";

    public const string KnownInviteEmail = "priya.shah@acme.corp";

    private const string LocalClientOrigin = "http://localhost:6400";

    private sealed record InviteSeed(string Email, int CreatedDaysAgo, int? AcceptedDaysAgo);

    private static readonly InviteSeed[] Invites =
    [
        new(KnownInviteEmail, 1, null),
        new("marcus.bell@acme.corp", 3, null),
        new("o.nwosu@acme.corp", 20, null),
        new("finn.larsson@acme.corp", 70, 69),
    ];

    private readonly ILogger<WorkspaceInviteSeeder> Logger;

    public WorkspaceInviteSeeder(ILogger<WorkspaceInviteSeeder> logger)
    {
        Logger = logger;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var acme = context.WorkspaceBySlug("acme-corp");
        var loginUser = context.Users[0];
        var random = new Random(42);
        var now = context.Now;

        context.WorkspaceInvites.AddRange(Invites.Select(seed =>
        {
            var createdAt = now.AddDays(-seed.CreatedDaysAgo);
            var isKnown = seed.Email == KnownInviteEmail;
            DateTime? acceptedAt = seed.AcceptedDaysAgo is { } acceptedDaysAgo ? now.AddDays(-acceptedDaysAgo) : null;

            return new WorkspaceInvite
            {
                Email = seed.Email.ToLowerInvariant(),
                WorkspaceId = acme.Id,
                Workspace = acme,
                Code = isKnown ? KnownInviteCode : RandomCode(random),
                InvitedByUserId = loginUser.Id,
                CreatedAt = createdAt,
                ExpiresAt = createdAt.AddDays(7),
                AcceptedAt = acceptedAt,
            };
        }));

        await dbContext.WorkspaceInvites.AddRangeAsync(context.WorkspaceInvites, ct);

        var acceptLink = WorkspaceInviteLinks.Create(LocalClientOrigin, KnownInviteCode, hasAccount: true);
        var registerLink = WorkspaceInviteLinks.Create(LocalClientOrigin, KnownInviteCode, hasAccount: false);

        Logger.LogInformation(
            "Local invite to {Workspace} for {Email}, code {Code}: register at {RegisterLink} or accept at {AcceptLink}",
            acme.Slug,
            KnownInviteEmail,
            KnownInviteCode,
            registerLink,
            acceptLink);
    }

    private static string RandomCode(Random random)
    {
        var bytes = new byte[16];

        random.NextBytes(bytes);

        return Convert.ToHexStringLower(bytes);
    }
}
