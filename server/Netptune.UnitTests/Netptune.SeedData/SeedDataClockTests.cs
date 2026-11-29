using FluentAssertions;

using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.SeedData.Automations;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public class SeedDataClockTests
{
    public static TheoryData<DateTime> EveryWeekday { get; } = new(
        new DateTime(2026, 11, 30, 0, 30, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 1, 0, 30, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 2, 0, 30, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 3, 0, 30, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 4, 0, 30, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 5, 0, 30, 0, DateTimeKind.Utc),
        new DateTime(2026, 12, 6, 0, 30, 0, DateTimeKind.Utc));

    [Theory]
    [MemberData(nameof(EveryWeekday))]
    public async Task Seed_ShouldProduceTheSameScenarios_OnEveryDayOfTheWeek(DateTime now)
    {
        var context = await SeedDataHarness.Run(now, TestContext.Current.CancellationToken);

        var openOverdueFlags = context.Flags.Count(flag => !flag.IsDeleted && flag.Name == "Overdue");
        var resolvedFlagTypes = context.Flags
            .Where(flag => flag.Resolution.HasValue)
            .Select(flag => flag.Resolution!.Value)
            .Distinct()
            .ToList();
        var failedEnabledRuns = context.AutomationRuns
            .Count(run => run.Status == AutomationRunStatus.Failed && run.AutomationRule.IsEnabled);
        var enabledRulesWithoutRuns = context.AutomationRules
            .Where(rule => rule.IsEnabled)
            .Count(rule => !context.AutomationRuns.Any(run => run.AutomationRule == rule));
        var overdueRule = context.AutomationRuleNamed(AutomationRuleCatalog.OverdueFlag);
        var overdueRuns = context.AutomationRuns.Count(run => run.AutomationRule == overdueRule);
        var latestEvent = context.EventRecords.Max(record => record.OccurredAt);
        var latestRun = context.AutomationRuns.Max(run => run.CreatedAt);
        var latestFlag = context.Flags.Max(flag => flag.CreatedAt);
        var raisedEvents = context.EventRecords.Count(record => record.EventKey == EventKeys.FlagRaised);

        openOverdueFlags.Should().BeGreaterThanOrEqualTo(3);
        resolvedFlagTypes.Should().BeEquivalentTo([FlagResolutionType.Resolved, FlagResolutionType.Dismissed]);
        failedEnabledRuns.Should().Be(2);
        enabledRulesWithoutRuns.Should().Be(0);
        overdueRuns.Should().BeInRange(6, 10);
        latestEvent.Should().BeBefore(now);
        latestRun.Should().BeBefore(now);
        latestFlag.Should().BeBefore(now);
        raisedEvents.Should().Be(context.Flags.Count);
    }
}
