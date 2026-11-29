using Netptune.Core.Entities;
using Netptune.Core.Requests;

namespace Netptune.SeedData.Automations;

public sealed record AutomationRuleSeed
{
    public required Workspace Workspace { get; init; }

    public required AutomationRuleRequest Request { get; init; }

    public required DateTime CreatedAt { get; init; }
}
