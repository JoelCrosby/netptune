using Netptune.Automation.Rules;
using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Services.Automations;
using Netptune.Data.Contexts;
using Netptune.SeedData.Automations;

namespace Netptune.SeedData.Seeders;

public sealed class AutomationRuleSeeder : ISeeder
{
    private readonly IAutomationActionRegistry ActionRegistry;

    public AutomationRuleSeeder(IAutomationActionRegistry actionRegistry)
    {
        ActionRegistry = actionRegistry;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var author = context.Users[0];
        var seeds = AutomationRuleCatalog.Build(context);

        foreach (var seed in seeds)
        {
            Validate(context, seed, author);

            context.AutomationRules.Add(CreateRule(seed, author));
        }

        await dbContext.AutomationRules.AddRangeAsync(context.AutomationRules, ct);
    }

    private void Validate(SeedContext context, AutomationRuleSeed seed, AppUser author)
    {
        var request = seed.Request;
        var requestError = AutomationValidation.Validate(request, ActionRegistry);

        if (requestError is not null)
        {
            throw new InvalidOperationException($"Seeded automation '{request.Name}' is invalid: {requestError}");
        }

        var requiredPermissions = AutomationPermissionPolicy.GetRequiredPermissions(request.Actions, ActionRegistry);
        var authorMembership = context.WorkspaceUsers
            .Single(member => member.Workspace == seed.Workspace && member.User == author);
        var isOwner = authorMembership.Role == WorkspaceRole.Owner;
        IEnumerable<string> authorPermissions = isOwner ? NetptunePermissions.All : authorMembership.Permissions;
        var authorHasPermissions = AutomationPermissionPolicy.HasRequiredPermissions(
            authorPermissions,
            requiredPermissions);
        var principal = context.ServiceAccountMembers.Single(member => member.User.Id == request.ExecutionUserId);
        var principalInWorkspace = principal.Workspace == seed.Workspace;
        var principalHasPermissions = AutomationPermissionPolicy.HasRequiredPermissions(
            principal.Permissions,
            requiredPermissions);
        var permissionsAreHeld = authorHasPermissions && principalInWorkspace && principalHasPermissions;

        if (!permissionsAreHeld)
        {
            var error = $"Seeded automation '{request.Name}' needs permissions its author or principal lacks.";

            throw new InvalidOperationException(error);
        }
    }

    private AutomationRule CreateRule(AutomationRuleSeed seed, AppUser author)
    {
        var request = seed.Request;

        return new AutomationRule
        {
            Workspace = seed.Workspace,
            Name = request.Name.Trim(),
            IsEnabled = request.IsEnabled,
            ExecutionUserId = request.ExecutionUserId,
            ProjectId = request.ProjectId,
            BoardId = request.BoardId,
            SprintId = request.SprintId,
            TriggerType = request.Trigger.Type,
            TriggerConfig = AutomationMapping.ToTriggerConfig(request.Trigger),
            OwnerId = author.Id,
            CreatedByUserId = author.Id,
            CreatedAt = seed.CreatedAt,
            Actions = request.Actions.Select((action, index) => new AutomationAction
            {
                Type = action.Type,
                SortOrder = index,
                Config = AutomationMapping.ToActionConfig(action, ActionRegistry),
                OwnerId = author.Id,
                CreatedByUserId = author.Id,
                CreatedAt = seed.CreatedAt,
            }).ToList(),
        };
    }
}
