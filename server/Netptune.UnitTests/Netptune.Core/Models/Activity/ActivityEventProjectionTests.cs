using System.Text.Json;

using FluentAssertions;

using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Models.Activity;

using Xunit;

namespace Netptune.UnitTests.Netptune.Core.Models.Activity;

public class ActivityEventProjectionTests
{
    [Fact]
    public void TryBuild_ShouldProjectASourceControlEvent_WithoutAnActor()
    {
        var envelope = new CanonicalEventEnvelope
        {
            EventId = Guid.NewGuid(),
            EventRecordId = 1,
            EventKey = EventKeys.SourceControlPullRequestOpened,
            SchemaVersion = 1,
            WorkspaceId = 3,
            SubjectType = EventEntityTypes.From(EntityType.Task),
            SubjectId = "12",
            OccurredAt = DateTime.UtcNow,
            RecordedAt = DateTime.UtcNow,
            RetentionClass = EventRetentionClasses.Audit,
            Payload = JsonDocument.Parse("{}").RootElement,
        };

        var isProjected = ActivityEventProjection.TryBuild(envelope, out var activity);

        isProjected.Should().BeTrue();
        activity.UserId.Should().BeNull();
        activity.Type.Should().Be(ActivityType.PullRequestOpened);
    }
}
