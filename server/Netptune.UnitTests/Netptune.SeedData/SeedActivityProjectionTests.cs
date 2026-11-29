using System.Net;

using FluentAssertions;

using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Models.Activity;
using Netptune.SeedData.Events;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public class SeedActivityProjectionTests
{
    [Fact]
    public void TryBuildFromLedger_ShouldReadBackTheActivityEvent_ThatALegacyPayloadWasBuiltFrom()
    {
        var original = new ActivityEvent
        {
            EntityType = EntityType.Task,
            EntityId = 12,
            WorkspaceId = 3,
            UserId = "user-1",
            Type = ActivityType.ModifyDescription,
            Field = TaskChangeField.Description,
            OldValue = "before",
            NewValue = "after",
            OldValueHash = "old-hash",
            NewValueHash = "new-hash",
            RecipientUserIds = ["user-2"],
        };
        var record = new EventRecord
        {
            EventId = Guid.NewGuid(),
            WorkspaceId = 3,
            EventKey = EventKeys.EntityActivityRecorded,
            SchemaVersion = 1,
            SubjectType = EventEntityTypes.From(EntityType.Task),
            SubjectId = "12",
            OccurredAt = DateTime.UtcNow,
            RecordedAt = DateTime.UtcNow,
            ActorUserId = "user-1",
            IpAddress = IPAddress.Loopback,
            UserAgent = "tests",
            RetentionClass = EventRetentionClasses.Audit,
            Payload = ActivityEventProjection.BuildPayload(original, new ActivityAncestors()),
        };

        var isProjected = SeedActivityProjection.TryBuildFromLedger(record, out var activity);

        isProjected.Should().BeTrue();
        activity.Should().BeEquivalentTo(original, options => options
            .Excluding(item => item.EventId)
            .Excluding(item => item.OccurredAt)
            .Excluding(item => item.IpAddress)
            .Excluding(item => item.UserAgent));
        activity.IpAddress.Should().Be("127.0.0.1");
        activity.UserAgent.Should().Be("tests");
    }
}
