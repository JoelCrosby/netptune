using Netptune.Core.Enums;

namespace Netptune.Core.Events.Tasks;

public static class TaskTransitionFields
{
    public static string For(TaskChangeField field) => field.ToString().ToLowerInvariant();
}
