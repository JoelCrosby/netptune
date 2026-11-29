namespace Netptune.Ai.Execution;

public interface IAiTitleGenerator
{
    Task<AiTitleResult> Generate(AiTitleRequest request, CancellationToken cancellationToken);
}
