using Netptune.Core.Models.Ai;

namespace Netptune.Ai.Tools;

public interface IAiToolRegistry
{
    IReadOnlyList<IAiTool> All { get; }

    IAiTool? Find(string name);

    IAiTool? FindProposer(string changeName);

    IReadOnlyList<AiToolDefinition> GetDefinitions();
}
