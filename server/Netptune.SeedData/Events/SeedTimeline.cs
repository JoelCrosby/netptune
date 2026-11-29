using Netptune.Core.Entities;

namespace Netptune.SeedData.Events;

public static class SeedTimeline
{
    // Shelved long enough ago for the spike cleanup's delayed delete to have already run.
    public const string LongShelvedSpike = "INF-35";

    public const int LongShelvedSpikeCreatedDaysAgo = 150;

    public static DateTime CommittedTaskCreatedAt(Sprint sprint, int sprintTaskIndex)
    {
        return sprint.StartedAt!.Value.AddDays(-7).AddHours(9).AddMinutes(sprintTaskIndex * 20);
    }

    public static DateTime AddedToSprintAt(Sprint sprint)
    {
        return sprint.StartedAt!.Value.AddDays(2).AddHours(10);
    }

    public static DateTime SprintProgressTime(Sprint sprint, int index, int taskCount, DateTime now)
    {
        var startedAt = sprint.StartedAt!.Value;
        var progressEnd = sprint.CompletedAt ?? now;
        var availableTicks = Math.Max(0, (progressEnd - startedAt).Ticks);

        return startedAt.AddTicks(availableTicks * (index + 1) / (taskCount + 1));
    }
}
