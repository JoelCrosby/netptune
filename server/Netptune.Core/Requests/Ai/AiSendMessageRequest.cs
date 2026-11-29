using Netptune.Core.Enums;
using Netptune.Core.Models.Ai;

namespace Netptune.Core.Requests.Ai;

public sealed record AiSendMessageRequest
{
    public Guid? ConversationId { get; init; }

    public required string Text { get; init; }

    public AiAnswerRequest? Answer { get; init; }

    public AiProvider? Provider { get; init; }

    public string? Model { get; init; }

    public AiEffort? Effort { get; init; }

    public AiClientContext? Context { get; init; }

    public string? Locale { get; init; }

    public bool Retry { get; init; }

    public AiReviseRequest? Revise { get; init; }
}
