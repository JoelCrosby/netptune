namespace Netptune.Core.SourceControl.Webhooks;

public enum SourceControlWebhookOutcome
{
    Accepted = 0,
    Duplicate = 1,
    Ignored = 2,
    InvalidSignature = 3,
    Unroutable = 4,
    NotEnabled = 5,
    ConnectionGone = 6,
}
