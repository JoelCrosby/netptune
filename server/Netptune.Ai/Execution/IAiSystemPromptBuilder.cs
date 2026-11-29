namespace Netptune.Ai.Execution;

public interface IAiSystemPromptBuilder
{
    Task<string> Build(string? locale, CancellationToken cancellationToken);
}
