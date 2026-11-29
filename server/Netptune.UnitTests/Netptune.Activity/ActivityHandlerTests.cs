using AutoFixture;

using Microsoft.Extensions.Options;

using Netptune.Activity.Handlers;
using Netptune.Activity.Realtime;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Models.Activity;
using Netptune.Core.Services.Notifications;
using Netptune.Core.UnitOfWork;
using Netptune.Services.Notifications;

using NSubstitute;

using Xunit;

namespace Netptune.UnitTests.Netptune.Activity;

public class ActivityHandlerTests
{
    private readonly Fixture Fixture = new();

    private readonly ActivityHandler Handler;

    private readonly INetptuneUnitOfWork UnitOfWork = Substitute.For<INetptuneUnitOfWork>();
    private readonly INotificationEventPublisher NotificationEvents = Substitute.For<INotificationEventPublisher>();
    private readonly IWorkspaceRefreshQueue RefreshQueue = Substitute.For<IWorkspaceRefreshQueue>();

    private readonly HashSet<Guid> PersistedEventIds = [];

    private const int WorkspaceId = 1;
    private const int EntityId = 99;
    private const string ActorUserId = "actor-user-id";
    private const string OtherUserId1 = "other-user-id-1";
    private const string OtherUserId2 = "other-user-id-2";

    private static readonly ActivityAncestors DefaultAncestors = new()
    {
        WorkspaceId = WorkspaceId,
        ProjectId = 1,
        BoardId = 1,
        BoardGroupId = 1,
        TaskId = 10,
        TaskScopeId = 42,
        ProjectKey = "PROJ",
        BoardKey = "board-1",
    };

    public ActivityHandlerTests()
    {
        UnitOfWork.Ancestors
            .GetProjectTaskAncestors(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(DefaultAncestors);

        UnitOfWork.Ancestors
            .GetBoardGroupAncestors(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(DefaultAncestors);

        UnitOfWork.Ancestors
            .GetBoardAncestors(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(DefaultAncestors);

        UnitOfWork.Ancestors
            .GetProjectAncestors(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(DefaultAncestors);

        UnitOfWork.Ancestors
            .GetSprintAncestors(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(DefaultAncestors);

        UnitOfWork.Ancestors
            .GetTaskScopes(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<int, TaskScopes>());

        UnitOfWork.EventRecords
            .AddAsync(Arg.Any<EventRecord>(), Arg.Any<CancellationToken>())
            .Returns(x =>
            {
                var log = x.Arg<EventRecord>();

                if (log.EventId is { } eventId)
                {
                    PersistedEventIds.Add(eventId);
                }

                return log;
            });

        UnitOfWork.EventRecords
            .GetExistingEventIds(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(x => x.Arg<IEnumerable<Guid>>().Where(PersistedEventIds.Contains).ToHashSet());

        UnitOfWork.WorkspaceUsers
            .GetWorkspaceUserIdsByWorkspaceIds(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<int, List<string>>
            {
                [WorkspaceId] = [ActorUserId, OtherUserId1, OtherUserId2],
            });

        UnitOfWork.UserPreferences
            .GetValues(Arg.Any<IEnumerable<string>>(), Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([]);

        UnitOfWork.Notifications
            .AddRangeAsync(Arg.Any<IEnumerable<Notification>>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        NotificationEvents
            .PublishManyAsync(Arg.Any<IEnumerable<UserNotificationEvent>>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        UnitOfWork.ActivityEntries
            .AddAsync(Arg.Any<ActivityEntry>(), Arg.Any<CancellationToken>())
            .Returns(x => x.Arg<ActivityEntry>());

        UnitOfWork.InvokeTransaction();

        var recipientResolver = new NotificationRecipientResolver(UnitOfWork);
        var subscriptionMatcher = new NotificationSubscriptionMatcher(UnitOfWork);
        var mergeOptions = Options.Create(new ActivityMergeOptions());

        Handler = new(
            UnitOfWork,
            NotificationEvents,
            RefreshQueue,
            recipientResolver,
            subscriptionMatcher,
            mergeOptions);
    }

    private ActivityEvent BuildEvent(string? userId = null, int? workspaceId = null) =>
        Fixture.Build<ActivityEvent>()
            .With(e => e.Type, ActivityType.Mention)
            .With(e => e.UserId, userId ?? ActorUserId)
            .With(e => e.WorkspaceId, workspaceId ?? WorkspaceId)
            .With(e => e.EntityId, EntityId)
            .With(e => e.RecipientUserIds, [OtherUserId1, OtherUserId2])
            .Without(e => e.Meta)
            .Create();

    [Fact]
    public async Task Handle_ShouldPersistEventRecord_ForEachEvent()
    {
        var message = new ActivityMessage([BuildEvent(), BuildEvent()]);

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.EventRecords.Received(2).AddAsync(Arg.Any<EventRecord>(), TestContext.Current.CancellationToken);

        await UnitOfWork.Received(3).CompleteAsync(TestContext.Current.CancellationToken);
        await UnitOfWork.Received(1).Transaction(Arg.Any<Func<Task>>(), Arg.Any<bool>());
    }

    [Fact]
    public async Task Handle_ShouldNotQueueAnActivityRefresh_ForChangesMadeByAUser()
    {
        var message = new ActivityMessage([BuildEvent(), BuildEvent()]);

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        RefreshQueue.DidNotReceiveWithAnyArgs().Enqueue(WorkspaceId, []);
    }

    [Fact]
    public async Task Handle_ShouldPersistEventId_OnEventRecord()
    {
        var @event = BuildEvent();
        var message = new ActivityMessage(@event);

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.EventRecords.Received(1).AddAsync(
            Arg.Is<EventRecord>(log => log.EventId == @event.EventId),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldWriteOneLedgerRow_WhenMessageIsRedelivered()
    {
        var message = new ActivityMessage(BuildEvent());

        await Handler.Handle(message, TestContext.Current.CancellationToken);
        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.EventRecords.Received(1).AddAsync(Arg.Any<EventRecord>(), TestContext.Current.CancellationToken);
        await UnitOfWork.Notifications.Received(1).AddRangeAsync(Arg.Any<IEnumerable<Notification>>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldWriteOneLedgerRow_WhenTheSameEventAppearsTwiceInOneMessage()
    {
        var @event = BuildEvent();
        var message = new ActivityMessage([@event, @event]);

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.EventRecords.Received(1).AddAsync(Arg.Any<EventRecord>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldCreateNotifications_ForAllRecipientsExcludingActor()
    {
        var message = new ActivityMessage(BuildEvent());

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.Notifications.Received(1).AddRangeAsync(Arg.Is<IEnumerable<Notification>>(notifications =>
            // ReSharper disable PossibleMultipleEnumeration
            notifications.Count() == 2 &&
            notifications.All(n => n.UserId != ActorUserId) &&
            notifications.Any(n => n.UserId == OtherUserId1) &&
            notifications.Any(n => n.UserId == OtherUserId2)), TestContext.Current.CancellationToken);
        // ReSharper enable PossibleMultipleEnumeration
    }

    [Fact]
    public async Task Handle_ShouldNotCreateNotifications_WhenRecipientsAreExplicitlyEmpty()
    {
        var @event = BuildEvent();
        @event = new ActivityEvent
        {
            EventId = @event.EventId,
            EntityType = @event.EntityType,
            UserId = @event.UserId,
            Type = @event.Type,
            EntityId = @event.EntityId,
            WorkspaceId = @event.WorkspaceId,
            OccurredAt = @event.OccurredAt,
            RecipientUserIds = [],
        };

        await Handler.Handle(new ActivityMessage(@event), TestContext.Current.CancellationToken);

        await UnitOfWork.Notifications.DidNotReceive().AddRangeAsync(
            Arg.Any<IEnumerable<Notification>>(),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldNotCreateNotifications_WhenRecipientsAreNotSpecified()
    {
        var @event = BuildEvent();
        @event = new ActivityEvent
        {
            EventId = @event.EventId,
            EntityType = @event.EntityType,
            UserId = @event.UserId,
            Type = @event.Type,
            EntityId = @event.EntityId,
            WorkspaceId = @event.WorkspaceId,
            OccurredAt = @event.OccurredAt,
        };

        await Handler.Handle(new ActivityMessage(@event), TestContext.Current.CancellationToken);

        await UnitOfWork.Notifications.DidNotReceive().AddRangeAsync(
            Arg.Any<IEnumerable<Notification>>(),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldNotCreateNotifications_WhenActorIsOnlyWorkspaceMember()
    {
        UnitOfWork.WorkspaceUsers
            .GetWorkspaceUserIdsByWorkspaceIds(Arg.Any<IEnumerable<int>>(), TestContext.Current.CancellationToken).Returns(new Dictionary<int, List<string>> { [WorkspaceId] = [ActorUserId] });

        var message = new ActivityMessage(BuildEvent());

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.Notifications.DidNotReceive().AddRangeAsync(Arg.Any<IEnumerable<Notification>>(), TestContext.Current.CancellationToken);
        await NotificationEvents.DidNotReceive().PublishManyAsync(
            Arg.Any<IEnumerable<UserNotificationEvent>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldSetCorrectNotificationFields()
    {
        var @event = Fixture.Build<ActivityEvent>()
            .With(e => e.Type, ActivityType.Mention)
            .With(e => e.UserId, ActorUserId)
            .With(e => e.WorkspaceId, WorkspaceId)
            .With(e => e.EntityId, Fixture.Create<int>())
            .With(e => e.EntityType, EntityType.Task)
            .With(e => e.RecipientUserIds, [OtherUserId1, OtherUserId2])
            .Without(e => e.Meta)
            .Create();

        var message = new ActivityMessage(@event);

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.Notifications.Received(1).AddRangeAsync(Arg.Is<IEnumerable<Notification>>(notifications =>
            notifications.All(n =>
                n.WorkspaceId == WorkspaceId &&
                n.EntityType == EntityType.Task &&
                n.ActivityType == @event.Type &&
                n.IsRead == false &&
                n.CreatedByUserId == ActorUserId)), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldPublishNotificationEvent_ForEachRecipient()
    {
        var message = new ActivityMessage(BuildEvent());

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await NotificationEvents.Received(1).PublishManyAsync(
            Arg.Is<IEnumerable<UserNotificationEvent>>(events =>
                events.Count() == 2 &&
                events.Any(e => e.UserId == OtherUserId1 && e.Event.IsRead == false) &&
                events.Any(e => e.UserId == OtherUserId2 && e.Event.IsRead == false) &&
                events.All(e => e.UserId != ActorUserId)),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldQueryWorkspaceUsersOnce_ForMultipleEventsInSameWorkspace()
    {
        var message = new ActivityMessage([BuildEvent(), BuildEvent(), BuildEvent()]);

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.WorkspaceUsers.Received(1).GetWorkspaceUserIdsByWorkspaceIds(Arg.Any<IEnumerable<int>>(), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldSkipWorkspace_WhenWorkspaceHasNoMembers()
    {
        UnitOfWork.WorkspaceUsers
            .GetWorkspaceUserIdsByWorkspaceIds(Arg.Any<IEnumerable<int>>(), TestContext.Current.CancellationToken)
            .Returns(new Dictionary<int, List<string>>());

        var message = new ActivityMessage(BuildEvent());

        await Handler.Handle(message, TestContext.Current.CancellationToken);

        await UnitOfWork.Notifications.DidNotReceive().AddRangeAsync(Arg.Any<IEnumerable<Notification>>(), TestContext.Current.CancellationToken);
    }
}
