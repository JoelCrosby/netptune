using System.Text.Json;

namespace Netptune.Ai.Tools;

public interface IAiTool
{
    string Name { get; }

    string Description { get; }

    AiToolKind Kind { get; }

    IReadOnlySet<string> RequiredPermissions { get; }

    JsonDocument InputSchema { get; }

    // A tool that proposes several kinds of change records each one under its own name, so handlers,
    // stored change sets and the client keep keying on the kind rather than on the tool that proposed it.
    IReadOnlyList<string> ProposedChanges => Kind == AiToolKind.Write ? [Name] : [];

    bool IsAvailable(IReadOnlySet<string> permissions)
    {
        return RequiredPermissions.All(permissions.Contains);
    }

    IReadOnlySet<string> GetRequiredPermissions(JsonElement arguments)
    {
        return RequiredPermissions;
    }

    IReadOnlySet<string> GetChangePermissions(string changeName, JsonElement payload)
    {
        return GetRequiredPermissions(payload);
    }

    // How a call reads in the assistant's work log. A tool that picks what it does from an argument
    // names it, so a run of list_records calls still says what each one listed.
    string DescribeCall(JsonElement arguments)
    {
        return Name;
    }

    Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken);
}
