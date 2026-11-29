namespace Netptune.Core.Requests.Ai;

public sealed record AiAnswerRequest
{
    public Guid QuestionId { get; init; }

    public List<string> SelectedLabels { get; init; } = [];

    public string? Text { get; init; }
}
