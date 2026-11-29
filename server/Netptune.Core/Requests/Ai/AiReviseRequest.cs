namespace Netptune.Core.Requests.Ai;

// Points the assistant at one proposal it already made, so a request to rework it does not
// depend on the reviewer describing which change they mean.
public sealed record AiReviseRequest
{
    public Guid ChangeSetId { get; init; }

    public long ChangeId { get; init; }
}
