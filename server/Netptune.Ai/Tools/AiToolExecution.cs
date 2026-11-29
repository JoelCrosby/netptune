namespace Netptune.Ai.Tools;

public sealed record AiToolExecution
{
    public required string Content { get; init; }

    public bool IsError { get; init; }

    public bool Truncated { get; init; }

    public static AiToolExecution Success(string content, bool truncated = false)
    {
        return new AiToolExecution { Content = content, Truncated = truncated };
    }

    public static AiToolExecution Failed(string message)
    {
        return new AiToolExecution { Content = message, IsError = true };
    }
}
