using System.Text.Json;

using FluentAssertions;

using Netptune.Core.Authorization;
using Netptune.Core.BaseEntities;
using Netptune.Core.Constants;
using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Preferences;
using Netptune.Query.Model;
using Netptune.Query.Schema;
using Netptune.Query.Tasks;
using Netptune.Query.Validation;
using Netptune.Query.Views;
using Netptune.SeedData;
using Netptune.SeedData.Seeders;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public sealed partial class SeedDataTests : IClassFixture<SeedDataFixture>
{
    private readonly SeedContext Context;

    public SeedDataTests(SeedDataFixture fixture)
    {
        Context = fixture.Context;
    }

    [Fact]
    public void Harness_ShouldFixUpForeignKeysBetweenPhases()
    {
        Context.Tasks.Should().OnlyContain(task => task.Id > 0 && task.WorkspaceId == task.Workspace!.Id);
        Context.Tasks.Should().OnlyContain(task => task.StatusId == task.Status!.Id);
        Context.EventRecords.Should().OnlyContain(record => record.Id > 0);
    }

    [Fact]
    public void ProjectScopeIds_ShouldStartAtOneAndBeContiguous()
    {
        foreach (var project in Context.Projects)
        {
            var scopeIds = Context.Tasks
                .Where(task => task.Project == project)
                .Select(task => task.ProjectScopeId)
                .Order()
                .ToList();

            scopeIds.Should().Equal(Enumerable.Range(1, scopeIds.Count));
            project.NextTaskScopeId.Should().Be(scopeIds.Count + 1);
        }
    }

    [Fact]
    public void Sprints_ShouldHaveAtMostOneActiveSprintPerProject()
    {
        var activeSprintsPerProject = Context.Sprints
            .Where(sprint => sprint.Status == SprintStatus.Active && !sprint.IsDeleted)
            .GroupBy(sprint => sprint.Project);

        activeSprintsPerProject.Should().OnlyContain(group => group.Count() == 1);
    }

    [Fact]
    public void Sprints_ShouldIncludeFuturePlanningSprintsAndOneCancelledSprint()
    {
        var today = Context.Now.Date;

        foreach (var project in Context.Projects)
        {
            var planning = Context.Sprints
                .Where(sprint => sprint.Project == project && sprint.Status == SprintStatus.Planning)
                .ToList();

            planning.Should().HaveCountGreaterThanOrEqualTo(1).And.HaveCountLessThanOrEqualTo(2);
            planning.Should().OnlyContain(sprint => sprint.StartDate > today && sprint.Goal != null);
            planning.Should().OnlyContain(sprint => Context.Tasks.Count(task => task.Sprint == sprint) == 4);
        }

        Context.Sprints.Count(sprint => sprint.Status == SprintStatus.Cancelled).Should().Be(1);
    }

    [Fact]
    public void Workspaces_ShouldHaveOneAdminAndOneViewerWithDefaultPermissions()
    {
        foreach (var workspace in Context.Workspaces)
        {
            var members = Context.WorkspaceUsers.Where(member => member.Workspace == workspace).ToList();

            members.Count(member => member.Role == WorkspaceRole.Admin).Should().Be(1);
            members.Count(member => member.Role == WorkspaceRole.Viewer).Should().Be(1);
            members.Count(member => member.Role == WorkspaceRole.Owner).Should().Be(1);
            members.Should().OnlyContain(member =>
                member.Permissions.SequenceEqual(WorkspaceRolePermissions.GetDefaultPermissions(member.Role)));
        }

        var devOps = Context.Workspaces.Single(workspace => workspace.Slug == "devops-platform");

        Context.UsersFor(devOps).Should().NotContain(user => user.Email == "finn.larsson@acme.corp");
    }

    [Fact]
    public void UsersReferencedInAWorkspace_ShouldBeMembersOfIt()
    {
        var references = new List<(int WorkspaceId, string? UserId)>();

        references.AddRange(Context.Projects.Select(item => (item.Workspace!.Id, item.Owner?.Id)));
        references.AddRange(Context.ProjectUsers.Select(item => (item.Project!.Workspace!.Id, (string?)item.User!.Id)));
        references.AddRange(Context.Boards.Select(item => (item.Workspace!.Id, item.Owner?.Id)));
        references.AddRange(Context.BoardGroups.Select(item => (item.Workspace!.Id, item.Owner?.Id)));
        references.AddRange(Context.Sprints.Select(item => (item.Workspace!.Id, item.Owner?.Id)));
        references.AddRange(Context.Tasks.Select(item => (item.Workspace!.Id, item.Owner?.Id)));
        references.AddRange(Context.Tags.Select(item => (item.Workspace!.Id, item.Owner?.Id)));
        references.AddRange(Context.TaskAssignees.Select(item => (item.ProjectTask.WorkspaceId, (string?)item.UserId)));
        references.AddRange(Context.Comments.Select(item => (item.WorkspaceId, item.Owner?.Id)));
        references.AddRange(Context.EventRecords.Select(item => (item.WorkspaceId!.Value, item.ActorUserId)));
        references.AddRange(Context.ActivityEntries.Select(item => (item.WorkspaceId, item.UserId)));
        references.AddRange(Context.Notifications.Select(item => (item.WorkspaceId, (string?)item.UserId)));
        references.AddRange(Context.Notifications.Select(item => (item.WorkspaceId, item.CreatedByUserId)));
        references.AddRange(Context.CommentMentions.Select(item => (item.WorkspaceId, (string?)item.UserId)));
        references.AddRange(Context.Reactions.Select(item => (item.WorkspaceId, item.OwnerId)));
        references.AddRange(Context.TaskPins.Select(item => (item.WorkspaceId, item.CreatedByUserId)));
        references.AddRange(Context.NotificationSubscriptions.Select(item => (item.WorkspaceId, (string?)item.UserId)));
        references.AddRange(Context.TaskViews.Select(item => (item.WorkspaceId, item.CreatedByUserId)));
        references.AddRange(Context.CommandPaletteRecentItems.Select(item => (item.WorkspaceId, (string?)item.UserId)));

        var memberships = Context.WorkspaceUsers
            .Concat(Context.ServiceAccountMembers)
            .Select(member => (member.Workspace.Id, member.User.Id))
            .ToHashSet();
        var nonMembers = references.Where(reference => !memberships.Contains((reference.WorkspaceId, reference.UserId!))).ToList();

        references.Should().NotContain(reference => reference.UserId == null);
        nonMembers.Should().BeEmpty();
    }

    [Fact]
    public void Tasks_ShouldAllHaveAPriorityAndSprintTasksStoryPoints()
    {
        Context.Tasks.Should().OnlyContain(task => task.Priority.HasValue);
        Context.Tasks.Select(task => task.Priority).Distinct().Should().HaveCount(5);
        Context.Tasks
            .Where(task => task.Sprint != null)
            .Should()
            .OnlyContain(task => task.EstimateType == EstimateType.StoryPoints && task.EstimateValue > 0);
        Context.Tasks.Should().Contain(task => task.EstimateType == EstimateType.Hours);
    }

    [Fact]
    public void StructuredDescriptions_ShouldReferenceATaskInTheSameProject()
    {
        var structured = Context.Tasks.Where(task => task.Description!.StartsWith("## Problem")).ToList();

        structured.GroupBy(task => task.Project).Should().HaveCount(Context.Projects.Count);
        structured.Should().OnlyContain(task => task.Description!.Contains($"[[task:{task.Project!.Key}-"));
        structured.Should().OnlyContain(task => task.Description!.Contains("- [ ]"));
        structured.Should().NotContain(task => task.Description!.Contains("{task:"));
    }

    [Fact]
    public void Comments_ShouldBeSpreadAcrossEveryProjectInCreationOrder()
    {
        var tasksById = Context.Tasks.ToDictionary(task => task.Id);
        var commentsByTask = Context.Comments.GroupBy(comment => comment.EntityId).ToList();

        Context.Comments.Should().HaveCountGreaterThan(100).And.HaveCountLessThan(220);
        commentsByTask.Select(group => tasksById[group.Key].Project).Distinct().Should().HaveCount(Context.Projects.Count);
        commentsByTask.Should().OnlyContain(group => group.Count() <= 4);

        foreach (var group in commentsByTask)
        {
            var times = group.Select(comment => comment.CreatedAt).ToList();

            times.Should().BeInAscendingOrder();
            times.Should().OnlyContain(time => time > tasksById[group.Key].CreatedAt && time < Context.Now);
        }

        Context.Comments.Should().NotContain(comment => comment.Body.Contains("{relatedTask}"));
    }

    [Fact]
    public void Events_ShouldAllBeCanonicalAndProjectable()
    {
        Context.EventRecords.Should().NotBeEmpty();
        Context.EventRecords
            .Where(record => record.SubjectType != "page" && !IsAutomationNotification(record))
            .Should()
            .NotContain(record => record.EventKey == EventKeys.EntityActivityRecorded);
        Context.EventRecords.Should().OnlyContain(record => record.ActorUserId != null);
        Context.EventRecords.Should().OnlyContain(record => IsNumeric(record.SubjectId));
        Context.EventRecords.Should().OnlyContain(record => record.SubjectType == record.SubjectType!.ToLowerInvariant());
        Context.EventRecords.Should().OnlyContain(record => record.RetentionClass == EventKeys.RetentionFor(record.EventKey));
        Context.EventRecords.Should().OnlyContain(record => record.OccurredAt < Context.Now);
        Context.EventRecords
            .Where(record => EventKeys.IsProjectedToActivity(record.EventKey))
            .Should()
            .OnlyContain(record => EventActivitySeeder.IsProjectable(record));
    }

    private static bool IsAutomationNotification(EventRecord record)
    {
        var isLegacyActivity = record.EventKey == EventKeys.EntityActivityRecorded;

        return isLegacyActivity && LegacyActivityType(record) == ActivityType.AutomationNotification;
    }

    private static ActivityType LegacyActivityType(EventRecord record)
    {
        return (ActivityType)record.Payload.RootElement.GetProperty("activityType").GetInt32();
    }

    private static ActivityType ExpectedActivityType(EventRecord record)
    {
        var isLegacyActivity = record.EventKey == EventKeys.EntityActivityRecorded;

        return isLegacyActivity ? LegacyActivityType(record) : EventKeys.ActivityTypeFor(record.EventKey, record.Payload.RootElement);
    }

    [Fact]
    public void Events_ShouldGiveEveryTaskACreationBeforeItsTransitions()
    {
        var eventsByTask = Context.EventRecords
            .Where(record => record.SubjectType == "task")
            .GroupBy(record => int.Parse(record.SubjectId!))
            .ToDictionary(group => group.Key, group => group.OrderBy(record => record.OccurredAt).ToList());

        eventsByTask.Keys.Should().BeEquivalentTo(Context.Tasks.Select(task => task.Id));
        eventsByTask.Values.Should().OnlyContain(events => events[0].EventKey == EventKeys.EntityCreated);
        eventsByTask.Values.Should().OnlyContain(events => events.Count(record => record.EventKey == EventKeys.EntityCreated) == 1);
        eventsByTask
            .Where(pair => !CreatedByAutomation(pair.Key))
            .Should()
            .OnlyContain(pair => pair.Value.Count >= 2);
    }

    [Fact]
    public void Events_ShouldEndEachTaskOnItsSeededStatus()
    {
        foreach (var task in Context.Tasks)
        {
            var lastStatusTransition = Context.EventRecords
                .Where(record => record.SubjectType == "task" && record.SubjectId == task.Id.ToString())
                .Where(record => record.EventKey == EventKeys.EntityFieldTransitioned)
                .Where(record => record.Payload.RootElement.GetProperty("field").GetString() == "status")
                .MaxBy(record => record.OccurredAt);
            var created = Context.EventRecords.Single(record =>
                record.EventKey == EventKeys.EntityCreated && record.SubjectId == task.Id.ToString());
            var finalStatusId = lastStatusTransition is null
                ? created.Payload.RootElement.GetProperty("statusId").GetInt32().ToString()
                : lastStatusTransition.Payload.RootElement.GetProperty("newValue").GetString();

            finalStatusId.Should().Be(task.StatusId.ToString(), $"task {task.Project!.Key}-{task.ProjectScopeId} history should end on its status");
        }
    }

    [Fact]
    public void ActivityEntries_ShouldReferenceExistingEventsAndCoverEveryProjectedEvent()
    {
        var eventIds = Context.EventRecords.Select(record => record.Id).ToHashSet();
        var projectedCount = Context.EventRecords.Count(EventActivitySeeder.IsProjectable);

        Context.ActivityEntries.Should().OnlyContain(entry => eventIds.Contains(entry.LastEventRecordId));
        Context.ActivityEntries.Sum(entry => entry.RevisionCount).Should().Be(projectedCount);
        Context.ActivityEntries.Should().OnlyContain(entry => !entry.IsOpen && entry.NotifiedAt != null);
        Context.ActivityEntries.Should().OnlyContain(entry => entry.LastOccurredAt >= entry.FirstOccurredAt);
        Context.ActivityEntries
            .Where(entry => entry.EntityType == EntityType.Task)
            .Should()
            .OnlyContain(entry => entry.TaskId == entry.EntityId && entry.BoardId != null && entry.ProjectId != null);
        Context.ActivityEntries.Should().Contain(entry => entry.RevisionCount > 1 && entry.ActivityType == ActivityType.Modify);
    }

    [Fact]
    public void Notifications_ShouldPointAtCanonicalEventsAndNeverTheActor()
    {
        Context.Notifications.Should().NotBeEmpty();
        Context.Notifications.Should().OnlyContain(notification => Context.EventRecords.Contains(notification.EventRecord));
        Context.Notifications.Should().OnlyContain(notification => notification.UserId != notification.CreatedByUserId);
        Context.Notifications.Should().Contain(notification => notification.UserId == Context.Users[0].Id);
        Context.Notifications
            .Where(notification => notification.ActivityEntryId is null)
            .Should()
            .OnlyContain(notification => notification.ActivityType == ExpectedActivityType(notification.EventRecord));
    }

    [Fact]
    public void Notifications_ShouldReachSubscribersOnlyForTheScopesAndEventsTheyChose()
    {
        var loginUserId = Context.Users[0].Id;
        var tasksById = Context.Tasks.ToDictionary(task => task.Id);
        var subscriptions = Context.NotificationSubscriptions.Where(subscription => subscription.UserId == loginUserId).ToList();
        var creationNotifications = Context.Notifications
            .Where(notification => notification.UserId == loginUserId && notification.ActivityType == ActivityType.Create)
            .ToList();
        var mergedNotifications = Context.Notifications.Where(notification => notification.ActivityEntryId is not null).ToList();
        var mergedEntryIds = Context.ActivityEntries.Select(entry => entry.Id).ToHashSet();

        creationNotifications.Should().NotBeEmpty();
        creationNotifications.Should().OnlyContain(notification => subscriptions.Any(subscription =>
            CoversCreation(subscription, tasksById[int.Parse(notification.EventRecord.SubjectId!)], notification.CreatedAt)));
        mergedNotifications.Should().NotBeEmpty();
        mergedNotifications.Should().OnlyContain(notification => mergedEntryIds.Contains(notification.ActivityEntryId!.Value));
    }

    private bool CoversCreation(NotificationSubscription subscription, ProjectTask task, DateTime notifiedAt)
    {
        var coversCreation = subscription.Events.HasFlag(NotificationSubscriptionEvents.TaskCreated);
        var existedThen = subscription.CreatedAt <= notifiedAt;
        var boardIds = Context.TaskBoardGroups
            .Where(placement => placement.ProjectTask == task)
            .Select(placement => placement.BoardGroup!.BoardId)
            .ToList();
        var coversScope = subscription.Scope switch
        {
            NotificationScope.Project => task.ProjectId == subscription.ScopeEntityId,
            NotificationScope.Board => boardIds.Contains(subscription.ScopeEntityId),
            NotificationScope.Sprint => task.SprintId == subscription.ScopeEntityId,
            _ => Context.TaskBoardGroups.Any(placement => placement.ProjectTask == task && placement.BoardGroupId == subscription.ScopeEntityId),
        };

        return coversCreation && existedThen && coversScope;
    }

    [Fact]
    public void ActiveSprints_ShouldRecordTheLateTaskAsAnAdditionOutsideTheCommitment()
    {
        var activeSprints = Context.Sprints.Where(sprint => sprint.Status == SprintStatus.Active).ToList();

        foreach (var sprint in activeSprints)
        {
            var sprintEvents = Context.EventRecords
                .Where(record => record.SubjectType == "sprint" && record.SubjectId == sprint.Id.ToString())
                .ToList();
            var addedMemberIds = sprintEvents
                .Where(record => record.EventKey == EventKeys.ScopeMemberChanged)
                .Select(record => record.Payload.RootElement.GetProperty("memberId").GetString())
                .ToList();
            var started = sprintEvents.Single(record => record.EventKey == EventKeys.ScopeLifecycleTransitioned);
            var committedIds = started.Payload.RootElement
                .GetProperty("commitment")
                .EnumerateArray()
                .Select(member => member.GetProperty("taskId").GetInt32().ToString())
                .ToList();

            addedMemberIds.Should().ContainSingle();
            committedIds.Should().NotContain(addedMemberIds[0]);
            committedIds.Should().HaveCount(Context.Tasks.Count(task => task.Sprint == sprint) - 1);
        }
    }

    [Fact]
    public void TaskRelations_ShouldStayInsideOneWorkspaceWithoutSelfLinksOrDuplicates()
    {
        var tasksById = Context.Tasks.ToDictionary(task => task.Id);
        var typesById = Context.RelationTypes.ToDictionary(type => type.Id);

        Context.TaskRelations.Should().OnlyContain(relation => relation.SourceTaskId != relation.TargetTaskId);
        Context.TaskRelations
            .Select(relation => (relation.SourceTaskId, relation.TargetTaskId, relation.RelationTypeId))
            .Should()
            .OnlyHaveUniqueItems();
        Context.TaskRelations.Should().OnlyContain(relation =>
            tasksById[relation.SourceTaskId].WorkspaceId == relation.WorkspaceId &&
            tasksById[relation.TargetTaskId].WorkspaceId == relation.WorkspaceId &&
            typesById[relation.RelationTypeId].WorkspaceId == relation.WorkspaceId);

        foreach (var workspace in Context.Workspaces)
        {
            var keys = Context.TaskRelations
                .Where(relation => relation.WorkspaceId == workspace.Id)
                .Select(relation => typesById[relation.RelationTypeId].Key)
                .ToList();

            keys.Should().HaveCountGreaterThanOrEqualTo(20);
            keys.Should().Contain(["parent-of", "blocks", "relates-to"]);
        }

        var duplicates = Context.TaskRelations.Where(relation => typesById[relation.RelationTypeId].Key == "duplicates").ToList();
        var acmeId = Context.WorkspaceBySlug("acme-corp").Id;

        duplicates.Should().HaveCountGreaterThanOrEqualTo(3);
        duplicates.Should().Contain(relation => relation.WorkspaceId == acmeId);
    }

    [Fact]
    public void TaskRelations_ShouldBeWeightedLikeProduction()
    {
        var typesById = Context.RelationTypes.ToDictionary(type => type.Id);
        var total = (double)Context.TaskRelations.Count;
        var shareByKey = Context.TaskRelations
            .GroupBy(relation => typesById[relation.RelationTypeId].Key)
            .ToDictionary(group => group.Key, group => group.Count() / total);

        shareByKey["parent-of"].Should().BeInRange(0.08, 0.16);
        shareByKey["blocks"].Should().BeInRange(0.3, 0.45);
        shareByKey["relates-to"].Should().BeInRange(0.4, 0.55);
        shareByKey["duplicates"].Should().BeInRange(0.02, 0.08);
    }

    [Fact]
    public void TaskRelations_ShouldFollowTheCategoryRules()
    {
        var typesById = Context.RelationTypes.ToDictionary(type => type.Id);
        var byCategory = Context.TaskRelations.ToLookup(relation => typesById[relation.RelationTypeId].Category);

        byCategory[RelationCategory.Related].Should().OnlyContain(relation => relation.SourceTaskId < relation.TargetTaskId);
        byCategory[RelationCategory.Hierarchy]
            .GroupBy(relation => relation.TargetTaskId)
            .Should()
            .OnlyContain(children => children.Count() == 1, "a task has a single parent");

        foreach (var category in new[] { RelationCategory.Hierarchy, RelationCategory.Dependency })
        {
            var edges = byCategory[category].Select(relation => (relation.SourceTaskId, relation.TargetTaskId)).ToList();

            HasCycle(edges).Should().BeFalse($"{category} relations must be acyclic");
        }
    }

    [Fact]
    public void TaskRelations_ShouldBlockOpenWorkAndMixDoneChildrenIntoEpics()
    {
        var tasksById = Context.Tasks.ToDictionary(task => task.Id);
        var typesById = Context.RelationTypes.ToDictionary(type => type.Id);
        var blocks = Context.TaskRelations.Where(relation => typesById[relation.RelationTypeId].Key == "blocks").ToList();
        var children = Context.TaskRelations
            .Where(relation => typesById[relation.RelationTypeId].Key == "parent-of")
            .Select(relation => tasksById[relation.TargetTaskId])
            .ToList();
        var duplicates = Context.TaskRelations
            .Where(relation => typesById[relation.RelationTypeId].Key == "duplicates")
            .Select(relation => tasksById[relation.SourceTaskId])
            .ToList();

        blocks.Should().OnlyContain(relation => IsOpenWork(tasksById[relation.SourceTaskId]));
        blocks.Should().OnlyContain(relation => tasksById[relation.TargetTaskId].Status!.Category != StatusCategory.Done);
        children.Should().Contain(task => task.Status!.Category == StatusCategory.Done);
        children.Should().Contain(task => task.Status!.Category != StatusCategory.Done);
        duplicates.Should().OnlyContain(task => IsClosed(task));

        foreach (var sprint in Context.Sprints.Where(sprint => sprint.Status == SprintStatus.Active))
        {
            blocks.Should().Contain(
                relation => tasksById[relation.TargetTaskId].Sprint == sprint,
                $"sprint {sprint.Name} should show a blocked task");
        }
    }

    [Fact]
    public void CommentMentions_ShouldNameWorkspaceMembersOtherThanTheAuthor()
    {
        var usersById = Context.Users.ToDictionary(user => user.Id);
        var memberships = Context.WorkspaceUsers
            .Concat(Context.ServiceAccountMembers)
            .Select(member => (member.Workspace.Id, member.User.Id))
            .ToHashSet();
        var mentionedCommentCount = Context.CommentMentions
            .Select(mention => mention.Comment)
            .Distinct(ReferenceEqualityComparer.Instance)
            .Count();

        Context.CommentMentions.Should().NotBeEmpty();
        mentionedCommentCount.Should().BeInRange(Context.Comments.Count / 10, Context.Comments.Count * 3 / 10);
        Context.CommentMentions.Should().OnlyContain(mention => mention.UserId != mention.Comment.Owner!.Id);
        Context.CommentMentions.Should().OnlyContain(mention => mention.WorkspaceId == mention.Comment.WorkspaceId);
        Context.CommentMentions.Should().OnlyContain(mention => IsMember(memberships, mention.WorkspaceId, mention.UserId));
        Context.CommentMentions.Should().OnlyContain(mention =>
            mention.Comment.Body.Contains($"@{usersById[mention.UserId].DisplayName} "));
        Context.CommentMentions
            .Select(mention => (mention.Comment, mention.UserId))
            .Should()
            .OnlyHaveUniqueItems();
    }

    [Fact]
    public void CommentEvents_ShouldAddressMentionedUsersAndNotifyTheLoginUser()
    {
        var loginUserId = Context.Users[0].Id;
        var commentEvents = Context.EventRecords.Where(record => record.EventKey == EventKeys.CommentCreated).ToList();
        var loginMentionComments = Context.CommentMentions
            .Where(mention => mention.UserId == loginUserId)
            .Select(mention => mention.Comment)
            .ToList();
        var loginCommentNotificationIds = Context.Notifications
            .Where(notification => notification.UserId == loginUserId)
            .Where(notification => notification.EventRecord.EventKey == EventKeys.CommentCreated)
            .Select(notification => notification.EventRecord.Payload.RootElement.GetProperty("commentId").GetInt32())
            .ToList();

        commentEvents.Should().HaveCount(Context.Comments.Count);

        foreach (var comment in Context.Comments)
        {
            var record = commentEvents.Single(item =>
                item.Payload.RootElement.GetProperty("commentId").GetInt32() == comment.Id);
            var recipients = record.Payload.RootElement
                .GetProperty("recipientUserIds")
                .EnumerateArray()
                .Select(item => item.GetString())
                .ToList();
            var mentioned = Context.CommentMentions
                .Where(mention => mention.Comment == comment)
                .Select(mention => mention.UserId)
                .ToList();

            record.SubjectId.Should().Be(comment.EntityId.ToString());
            record.ActorUserId.Should().Be(comment.Owner!.Id);
            recipients.Should().BeEquivalentTo(mentioned);
        }

        loginMentionComments.Should().NotBeEmpty();
        loginCommentNotificationIds.Should().OnlyHaveUniqueItems();
        loginCommentNotificationIds.Should().Contain(loginMentionComments.Select(comment => comment.Id));
    }

    [Fact]
    public void Reactions_ShouldUseSupportedValuesOncePerPerson()
    {
        var reactedCommentCount = Context.Reactions
            .Select(reaction => reaction.Comment)
            .Distinct(ReferenceEqualityComparer.Instance)
            .Count();

        Context.Reactions.Should().NotBeEmpty();
        reactedCommentCount.Should().BeInRange(Context.Comments.Count / 4, Context.Comments.Count / 2);
        Context.Reactions.Should().OnlyContain(reaction => ReactionValues.All.Contains(reaction.Value));
        Context.Reactions.Should().OnlyContain(reaction => reaction.OwnerId != reaction.Comment!.Owner!.Id);
        Context.Reactions
            .Select(reaction => (reaction.Comment, reaction.OwnerId, reaction.Value))
            .Should()
            .OnlyHaveUniqueItems();
        Context.Reactions.GroupBy(reaction => reaction.Comment).Should().OnlyContain(group => group.Count() <= 3);
        Context.Reactions.Should().Contain(reaction => reaction.Value == "❤️");
    }

    [Fact]
    public void TaskPins_ShouldCoverEveryScopeAndRespectTheUniqueIndexes()
    {
        var tasksById = Context.Tasks.ToDictionary(task => task.Id);
        var userPins = Context.TaskPins.Where(pin => pin.Scope == TaskPinScope.User).ToList();
        var sharedPins = Context.TaskPins.Where(pin => pin.Scope != TaskPinScope.User).ToList();

        Context.TaskPins.Select(pin => pin.Scope).Distinct().Should().HaveCount(4);
        Context.TaskPins.Should().OnlyContain(pin => tasksById[pin.ProjectTaskId].WorkspaceId == pin.WorkspaceId);
        Context.TaskPins.Should().OnlyContain(pin => pin.CreatedByUserId != null && pin.OwnerId == pin.CreatedByUserId);
        userPins.Should().OnlyContain(pin => pin.ScopeEntityId == pin.WorkspaceId);
        userPins.Select(pin => (pin.ProjectTaskId, pin.ScopeEntityId, pin.CreatedByUserId)).Should().OnlyHaveUniqueItems();
        sharedPins.Select(pin => (pin.ProjectTaskId, pin.Scope, pin.ScopeEntityId)).Should().OnlyHaveUniqueItems();
        Context.TaskPins
            .Where(pin => pin.Scope == TaskPinScope.Workspace)
            .Select(pin => pin.WorkspaceId)
            .Should()
            .BeEquivalentTo(Context.Workspaces.Select(workspace => workspace.Id));
        Context.TaskPins
            .GroupBy(pin => (pin.WorkspaceId, pin.Scope, pin.ScopeEntityId))
            .Should()
            .OnlyContain(group => CountsUpFromZero(group.Select(pin => pin.SortOrder).ToList()));
    }

    [Fact]
    public void NotificationSubscriptions_ShouldBeUniqueAndGiveEveryoneOne()
    {
        var loginUserId = Context.Users[0].Id;

        Context.NotificationSubscriptions
            .Select(subscription => (subscription.WorkspaceId, subscription.UserId, subscription.Scope, subscription.ScopeEntityId))
            .Should()
            .OnlyHaveUniqueItems();
        Context.NotificationSubscriptions.Should().OnlyContain(subscription =>
            subscription.Events != NotificationSubscriptionEvents.None &&
            (subscription.Events & ~NotificationSubscriptionEvents.All) == 0);
        Context.NotificationSubscriptions.Select(subscription => subscription.UserId).Distinct().Should().HaveCount(Context.Users.Count);
        Context.NotificationSubscriptions.Count(subscription => subscription.UserId == loginUserId).Should().Be(3);
        Context.NotificationSubscriptions.Select(subscription => subscription.Scope).Distinct().Should().HaveCount(4);
    }

    [Fact]
    public void TaskViews_ShouldPassQueryValidationAndReferenceTheirWorkspace()
    {
        Context.TaskViews.Should().HaveCount(4);
        Context.TaskViews.Select(view => (view.WorkspaceId, view.Slug)).Should().OnlyHaveUniqueItems();
        Context.TaskViews.Should().Contain(view => !view.IsShared).And.Contain(view => view.IsShared);

        foreach (var view in Context.TaskViews)
        {
            var definition = view.Definition.Deserialize<TaskViewDefinition>(JsonOptions.Default)!;
            var validation = QueryValidator.Validate(TaskFieldCatalog.Instance, definition.Query);
            var missingReferences = MissingReferences(view.WorkspaceId, definition.Query);

            definition.Version.Should().Be(TaskViewDefinition.CurrentVersion);
            definition.Query.CountConditions().Should().BeGreaterThan(0);
            validation.Errors.Should().BeEmpty($"view '{view.Name}' should be a query the app accepts");
            missingReferences.Should().BeEmpty($"view '{view.Name}' should only reference rows in its workspace");
            view.Slug.Should().StartWith(view.Name.ToUrlSlug());
        }
    }

    [Fact]
    public void UserPreferences_ShouldMatchTheRegisteredDefinitions()
    {
        var registry = new PreferenceDefinitionRegistry();
        var loginUserId = Context.Users[0].Id;

        Context.UserPreferences.Should().OnlyContain(preference => preference.UserId == loginUserId);
        Context.UserPreferences
            .Select(preference => (preference.UserId, preference.WorkspaceId, preference.Key))
            .Should()
            .OnlyHaveUniqueItems();

        foreach (var preference in Context.UserPreferences)
        {
            var definition = registry.Find(preference.Key);
            var scope = preference.WorkspaceId is null ? PreferenceScopes.Global : PreferenceScopes.Workspace;

            definition.Should().NotBeNull($"'{preference.Key}' should be a registered preference");
            definition!.AllowedScopes.Should().Contain(scope, $"'{preference.Key}' should allow the {scope} scope");
            var isValid = PreferenceValueValidator.IsValid(definition, scope, preference.Value.RootElement, preference.WorkspaceId);

            isValid.Should().BeTrue($"'{preference.Key}' should hold a valid value");
        }

        var pinned = Context.UserPreferences.Single(preference => preference.Key == PreferenceKeys.ViewsPinnedIds);
        var pinnedIds = pinned.Value.RootElement.EnumerateArray().Select(item => item.GetInt32()).ToList();
        var viewIds = Context.TaskViews.Where(view => view.WorkspaceId == pinned.WorkspaceId).Select(view => view.Id);

        pinnedIds.Should().HaveCount(2).And.BeSubsetOf(viewIds);

        var hidden = Context.UserPreferences.Single(preference => preference.Key == PreferenceKeys.BoardHiddenGroupIds);

        foreach (var board in hidden.Value.RootElement.EnumerateObject())
        {
            var boardId = int.Parse(board.Name);
            var groupIds = Context.BoardGroups.Where(group => group.Board!.Id == boardId).Select(group => group.Id);

            Context.Boards.Single(item => item.Id == boardId).WorkspaceId.Should().Be(hidden.WorkspaceId);
            board.Value.EnumerateArray().Select(item => item.GetInt32()).Should().BeSubsetOf(groupIds);
        }
    }

    [Fact]
    public void CommandPaletteRecentItems_ShouldUseAppRoutesAndUniqueUrls()
    {
        var acme = Context.Workspaces.Single(workspace => workspace.Slug == "acme-corp");
        string[] knownTypes = ["task", "project", "board", "sprint", "page", "place"];

        Context.CommandPaletteRecentItems.Should().HaveCount(9);
        Context.CommandPaletteRecentItems.Select(item => (item.UserId, item.WorkspaceId, item.Url)).Should().OnlyHaveUniqueItems();
        Context.CommandPaletteRecentItems.Should().OnlyContain(item => knownTypes.Contains(item.Type));
        Context.CommandPaletteRecentItems.Should().OnlyContain(item => item.WorkspaceId == acme.Id && item.Url.StartsWith("/acme-corp/"));
        Context.CommandPaletteRecentItems.Should().OnlyContain(item => item.Type == "place" || IsNumeric(item.EntityId));
        Context.CommandPaletteRecentItems
            .Where(item => item.Type == "task")
            .Should()
            .OnlyContain(item => Context.Tasks.Any(task =>
                task.Id.ToString() == item.EntityId &&
                item.Url == $"/acme-corp/tasks/{task.Project!.Key}-{task.ProjectScopeId}"));
        Context.CommandPaletteRecentItems
            .Where(item => item.Type == "page")
            .Should()
            .ContainSingle()
            .Which.Should()
            .Match<CommandPaletteRecentItem>(item => Context.Pages.Any(page =>
                page.Id.ToString() == item.EntityId &&
                page.WorkspaceId == acme.Id &&
                item.Url == $"/acme-corp/pages/{page.Slug}"));
    }

    private List<string> MissingReferences(int workspaceId, QueryGroup group)
    {
        var conditions = group.Conditions.Concat(group.Groups.SelectMany(nested => nested.Conditions));
        var missing = new List<string>();

        foreach (var condition in conditions)
        {
            var field = TaskFieldCatalog.Instance.Find(condition.Field)!;
            var isEntityReference = field.OptionSource is not null && field.EnumType is null;

            if (!isEntityReference)
            {
                continue;
            }

            var known = KnownValues(workspaceId, field.OptionSource!);

            var unknownValues = condition.Values.Where(value => !known.Contains(NormalizeReference(field.OptionSource!, value)));

            missing.AddRange(unknownValues);
        }

        return missing;
    }

    private HashSet<string> KnownValues(int workspaceId, string optionSource)
    {
        var values = optionSource switch
        {
            QueryOptionSources.Statuses => IdsIn(Context.Statuses, workspaceId),
            QueryOptionSources.Projects => IdsIn(Context.Projects, workspaceId),
            QueryOptionSources.Sprints => IdsIn(Context.Sprints, workspaceId),
            QueryOptionSources.Boards => IdsIn(Context.Boards, workspaceId),
            QueryOptionSources.RelationTypes => IdsIn(Context.RelationTypes, workspaceId),
            QueryOptionSources.Members => Context.UsersFor(Context.Workspaces.Single(item => item.Id == workspaceId)).Select(item => item.Id),
            QueryOptionSources.Tags => Context.Tags.Where(item => item.WorkspaceId == workspaceId).Select(item => item.Name),
            _ => throw new InvalidOperationException($"Unknown option source '{optionSource}'"),
        };

        return values.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> IdsIn<TEntity>(IEnumerable<TEntity> entities, int workspaceId)
        where TEntity : WorkspaceEntity<int>
    {
        return entities.Where(item => item.WorkspaceId == workspaceId).Select(item => item.Id.ToString());
    }

    private static string NormalizeReference(string optionSource, string value)
    {
        var isRelation = optionSource == QueryOptionSources.RelationTypes;
        var reference = isRelation ? TaskRelationReference.Parse(value) : null;

        return reference?.RelationTypeId.ToString() ?? value.Trim();
    }

    private static bool CountsUpFromZero(List<double> sortOrders)
    {
        var expected = Enumerable.Range(0, sortOrders.Count).Select(index => (double)index);

        return sortOrders.Order().SequenceEqual(expected);
    }

    private static bool HasCycle(List<(int Source, int Target)> edges)
    {
        var targetsBySource = edges.ToLookup(edge => edge.Source, edge => edge.Target);
        var visiting = new HashSet<int>();
        var visited = new HashSet<int>();

        bool Visit(int node)
        {
            if (visiting.Contains(node))
            {
                return true;
            }

            if (!visited.Add(node))
            {
                return false;
            }

            visiting.Add(node);

            var reachesCycle = targetsBySource[node].Any(Visit);

            visiting.Remove(node);

            return reachesCycle;
        }

        return edges.Select(edge => edge.Source).Distinct().Any(Visit);
    }

    private static bool IsOpenWork(ProjectTask task)
    {
        return task.Status!.Category is StatusCategory.Active or StatusCategory.Todo;
    }

    private static bool IsClosed(ProjectTask task)
    {
        return task.Status!.Category is StatusCategory.Done or StatusCategory.Inactive;
    }

    private static bool IsMember(HashSet<(int, string)> memberships, int workspaceId, string userId)
    {
        return memberships.Contains((workspaceId, userId));
    }

    private static bool IsNumeric(string? value) => int.TryParse(value, out _);
}
