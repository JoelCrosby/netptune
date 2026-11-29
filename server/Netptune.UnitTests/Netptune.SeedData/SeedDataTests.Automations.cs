using System.Text.Json;
using System.Text.RegularExpressions;

using FluentAssertions;

using Microsoft.Extensions.DependencyInjection;

using Netptune.Automation.Actions;
using Netptune.Automation.Rules;
using Netptune.Core.Authentication;
using Netptune.Core.Authorization;
using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Events.Tasks;
using Netptune.Core.Models.Automations;
using Netptune.Core.Requests;
using Netptune.Core.Services.Automations;
using Netptune.Core.ViewModels.Automations;
using Netptune.SeedData.Automations;
using Netptune.SeedData.Seeders;
using Netptune.Transfer.Definitions;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public sealed partial class SeedDataTests
{
    private static readonly IAutomationActionRegistry ActionRegistry = new ServiceCollection()
        .AddNetptuneAutomationActions()
        .BuildServiceProvider()
        .GetRequiredService<IAutomationActionRegistry>();

    [GeneratedRegex("^svc-[0-9]+-[0-9a-f]{32}$")]
    private static partial Regex ServiceAccountUserNamePattern();

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex InviteCodePattern();

    [Fact]
    public void ServiceAccounts_ShouldBeCompleteAccountsInTheirWorkspace()
    {
        var loginUser = Context.Users[0];

        Context.ServiceAccounts.Should().HaveCount(Context.Workspaces.Count + 1);

        foreach (var account in Context.ServiceAccounts)
        {
            var user = account.User;
            var memberships = Context.ServiceAccountMembers.Where(member => member.User == user).ToList();
            var owners = Context.ServiceAccountOwners.Where(owner => owner.ServiceAccount == account).ToList();
            var humanMemberIds = Context.UsersFor(account.Workspace).Select(member => member.Id).ToHashSet();

            user.UserType.Should().Be(AppUserType.ServiceAccount);
            user.Id.Should().Be(account.UserId);
            user.UserName.Should().MatchRegex(ServiceAccountUserNamePattern()).And.StartWith($"svc-{account.WorkspaceId}-");
            user.Email.Should().Be($"{user.UserName}@service.netptune.invalid");
            user.NormalizedUserName.Should().Be(user.UserName!.ToUpperInvariant());
            user.EmailConfirmed.Should().BeTrue();
            user.LockoutEnabled.Should().BeTrue();
            user.PasswordHash.Should().BeNull();
            account.DisabledAt.Should().BeNull();
            memberships.Should().ContainSingle().Which.Workspace.Should().Be(account.Workspace);
            memberships[0].Role.Should().Be(WorkspaceRole.Member);
            memberships[0].Permissions.Should().NotBeEmpty().And.OnlyContain(permission => IsKnownPermission(permission));
            owners.Should().Contain(owner => owner.UserId == loginUser.Id);
            owners.Should().OnlyContain(owner => humanMemberIds.Contains(owner.UserId));
        }

        Context.ServiceAccountUsers.Select(user => user.Id).Should().OnlyHaveUniqueItems();
        Context.ServiceAccountUsers.Select(user => user.NormalizedUserName).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void ServiceAccounts_ShouldNeverBePickedAsPeople()
    {
        var serviceUserIds = Context.ServiceAccountUsers.Select(user => user.Id).ToHashSet();
        var automationTasks = Context.AutomationOutcomes
            .Select(outcome => outcome.CreatedTask)
            .Where(task => task is not null)
            .ToHashSet();
        var automationComments = Context.AutomationOutcomes
            .Select(outcome => outcome.Comment)
            .Where(comment => comment is not null)
            .ToHashSet();

        Context.Users.Should().OnlyContain(user => user.UserType == AppUserType.User);
        Context.WorkspaceUsers.Should().NotContain(member => serviceUserIds.Contains(member.User.Id));

        foreach (var workspace in Context.Workspaces)
        {
            Context.UsersFor(workspace).Should().NotContain(user => serviceUserIds.Contains(user.Id));
            Context.ContributorsFor(workspace).Should().NotContain(user => serviceUserIds.Contains(user.Id));
        }

        Context.TaskAssignees.Should().NotContain(assignee => serviceUserIds.Contains(assignee.UserId));
        Context.Tasks
            .Where(task => !automationTasks.Contains(task))
            .Should()
            .NotContain(task => serviceUserIds.Contains(task.Owner!.Id));
        Context.Comments
            .Where(comment => !automationComments.Contains(comment))
            .Should()
            .NotContain(comment => serviceUserIds.Contains(comment.Owner!.Id));
        Context.CommentMentions.Should().NotContain(mention => serviceUserIds.Contains(mention.UserId));
        Context.Notifications.Should().NotContain(notification => serviceUserIds.Contains(notification.UserId));
        Context.ProjectUsers.Should().NotContain(member => serviceUserIds.Contains(member.User!.Id));
        Context.Boards.Should().NotContain(board => serviceUserIds.Contains(board.Owner!.Id));
    }

    [Fact]
    public void ApiCredential_ShouldAuthenticateWithTheLoggedToken()
    {
        var credential = Context.ApiCredentials.Should().ContainSingle().Subject;
        var account = credential.ServiceAccount;
        var membership = Context.MembershipOf(account);
        var token = SeedServiceAccounts.CiCredentialToken.Token;
        var now = Context.Now;

        var parsed = ApiCredentialToken.TryParse(token, out var credentialId, out var presentedHash);

        parsed.Should().BeTrue();
        credentialId.Should().Be(credential.Id);
        presentedHash.Should().Equal(credential.SecretHash);
        token.Should().StartWith(credential.TokenPrefix + credentialId.ToString("N")[16..]);
        credential.TokenPrefix.Should().Be($"ntp_{credentialId.ToString("N")[..16]}");
        account.User.Firstname.Should().Be(SeedServiceAccounts.CiIntegrationName);
        account.Workspace.Slug.Should().Be(SeedServiceAccounts.CiWorkspaceSlug);
        credential.RevokedAt.Should().BeNull();
        credential.ExpiresAt.Should().BeAfter(now.AddDays(364)).And.BeOnOrBefore(credential.CreatedAt.AddDays(366));
        credential.CreatedAt.Should().BeBefore(now);
        credential.Scopes.Should().Equal(membership.Permissions.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AutomationRules_ShouldRoundTripThroughAutomationMapping()
    {
        Context.AutomationRules.Should().HaveCount(8);
        Context.AutomationRules.Where(rule => rule.Workspace!.Slug == "acme-corp").Should().HaveCount(6);

        foreach (var rule in Context.AutomationRules)
        {
            var viewModel = rule.ToViewModel(ActionRegistry);
            var request = new AutomationRuleRequest
            {
                Name = viewModel.Name,
                ExecutionUserId = viewModel.ExecutionUserId,
                ProjectId = viewModel.ProjectId,
                BoardId = viewModel.BoardId,
                SprintId = viewModel.SprintId,
                Trigger = ToTriggerRequest(viewModel.Trigger),
                Actions = viewModel.Actions.Select(ToActionRequest).ToList(),
            };
            var triggerConfig = AutomationMapping.ToTriggerConfig(request.Trigger);
            var actionConfigs = request.Actions.Select(action => AutomationMapping.ToActionConfig(action, ActionRegistry));
            var storedActionConfigs = rule.Actions.OrderBy(action => action.SortOrder).Select(action => action.Config);
            var scopeCount = new[] { rule.ProjectId, rule.BoardId, rule.SprintId }.Count(scope => scope.HasValue);

            AutomationValidation.Validate(request, ActionRegistry).Should().BeNull(rule.Name);
            Json(triggerConfig).Should().Be(Json(rule.TriggerConfig), rule.Name);
            actionConfigs.Select(Json).Should().Equal(storedActionConfigs.Select(Json), rule.Name);
            scopeCount.Should().BeLessThanOrEqualTo(1);
            rule.Actions.Select(action => action.SortOrder).Should().Equal(Enumerable.Range(0, rule.Actions.Count));
        }

        Context.AutomationRules
            .Select(rule => rule.TriggerType)
            .Should()
            .NotContain(type => AutomationSourceControlTrigger.IsPullRequest(type));
    }

    [Fact]
    public void AutomationPrincipals_ShouldHoldEveryPermissionTheirRulesNeed()
    {
        foreach (var rule in Context.AutomationRules)
        {
            var principal = Context.ServiceAccountMembers.Single(member => member.User.Id == rule.ExecutionUserId);
            var account = Context.ServiceAccounts.Single(item => item.UserId == rule.ExecutionUserId);
            var author = Context.WorkspaceUsers
                .Single(member => member.Workspace == rule.Workspace && member.User.Id == rule.CreatedByUserId);
            var authorPermissions = author.Role == WorkspaceRole.Owner ? NetptunePermissions.All.ToList() : author.Permissions;
            var required = AutomationPermissionPolicy.GetRequiredPermissions(rule.Actions, ActionRegistry);

            principal.Workspace.Should().Be(rule.Workspace);
            account.User.Firstname.Should().Be(SeedServiceAccounts.AutomationBotName);
            AutomationPermissionPolicy.HasRequiredPermissions(principal.Permissions, required).Should().BeTrue(rule.Name);
            AutomationPermissionPolicy.HasRequiredPermissions(authorPermissions, required).Should().BeTrue(rule.Name);
        }
    }

    [Fact]
    public void AutomationRuns_ShouldHaveUniqueIdempotencyKeysInTheAppsFormat()
    {
        var runKeys = Context.AutomationRuns.Select(run => run.IdempotencyKey).ToList();
        var results = Context.AutomationRuns.SelectMany(run => run.ActionResults).ToList();
        var scheduledKeys = Context.ScheduledAutomationActions.Select(action => action.IdempotencyKey).ToList();
        var taskIds = Context.Tasks.Select(task => task.Id).ToHashSet();

        runKeys.Should().OnlyHaveUniqueItems();
        results.Select(result => result.IdempotencyKey).Should().OnlyHaveUniqueItems();
        scheduledKeys.Should().OnlyHaveUniqueItems();
        runKeys.Should().OnlyContain(key => key.Length <= 512);
        scheduledKeys.Should().OnlyContain(key => key.Length <= 768);

        foreach (var run in Context.AutomationRuns)
        {
            var actions = run.AutomationRule.Actions.OrderBy(action => action.SortOrder).ToList();
            var orderedResults = run.ActionResults.OrderBy(result => result.SortOrder).ToList();

            run.IdempotencyKey.Should().StartWith($"rule:{run.AutomationRuleId}:task:{run.EntityId}:");
            run.EntityType.Should().Be(EntityType.Task);
            taskIds.Should().Contain(run.EntityId!.Value);
            run.TriggerType.Should().Be(run.AutomationRule.TriggerType);
            run.CreatedAt.Should().BeBefore(Context.Now).And.BeOnOrAfter(run.AutomationRule.CreatedAt);
            orderedResults.Select(result => result.AutomationActionId).Should().Equal(actions.Select(action => action.Id));
            orderedResults.Should().OnlyContain(result => result.IdempotencyKey == $"{run.IdempotencyKey}:action:{result.AutomationActionId}");
            orderedResults.Should().NotContain(result => result.Status == AutomationActionResultStatus.Pending);
        }
    }

    [Fact]
    public void AutomationRuns_ShouldFailOnlyWithTheAppsMessageCodes()
    {
        var principalCodes = new[]
        {
            AutomationMessage.PrincipalDisabled.Code,
            AutomationMessage.PrincipalLacksPermissions.Code,
        };
        var failedRuns = Context.AutomationRuns.Where(run => run.Status == AutomationRunStatus.Failed).ToList();
        var enabledRules = Context.AutomationRules.Where(rule => rule.IsEnabled).ToList();

        failedRuns.Should().OnlyContain(run => principalCodes.Contains(run.MessageCode) && run.Message != null);
        failedRuns
            .SelectMany(run => run.ActionResults)
            .Should()
            .OnlyContain(result =>
                result.Status == AutomationActionResultStatus.Skipped &&
                result.MessageCode == AutomationMessage.NotRunWhileUnauthorized.Code);
        failedRuns.Count(run => run.AutomationRule.IsEnabled).Should().Be(2);
        Context.AutomationRuns.Should().NotContain(run => run.Status == AutomationRunStatus.Skipped);
        enabledRules.Should().OnlyContain(rule => Context.AutomationRuns.Any(run => run.AutomationRule == rule));
        enabledRules.Should().OnlyContain(rule => Context.AutomationRuns.Count(run => run.AutomationRule == rule) <= 10);
    }

    [Fact]
    public void DisabledRule_ShouldCarryTheCircuitBreakerReasonForItsFailures()
    {
        var rule = Context.AutomationRules.Should().ContainSingle(item => !item.IsEnabled).Subject;
        var runs = Context.AutomationRuns.Where(run => run.AutomationRule == rule).ToList();
        var expected = AutomationMessage.DisabledAfterFailures(runs.Count, TimeSpan.FromHours(1));
        var disabledEvent = Context.EventRecords.Single(record => record.EventKey == EventKeys.AutomationRuleAutoDisabled);

        runs.Should().HaveCount(20).And.OnlyContain(run => run.Status == AutomationRunStatus.Failed);
        runs.Should().OnlyContain(run => run.CreatedAt <= rule.AutoDisabledAt && run.CreatedAt > rule.AutoDisabledAt!.Value.AddHours(-1));
        rule.AutoDisabledReasonCode.Should().Be(expected.Code);
        rule.AutoDisabledReasonArguments.Should().Equal(expected.Arguments);
        rule.AutoDisabledReason.Should().Be(expected.Text);
        disabledEvent.SubjectId.Should().Be(rule.Id.ToString());
        disabledEvent.ActorUserId.Should().Be(rule.ExecutionUserId);
    }

    [Fact]
    public void Flags_ShouldBeUniquePerRuleAndTaskWhileOpen()
    {
        var openFlags = Context.Flags.Where(flag => !flag.IsDeleted).ToList();
        var resolvedFlags = Context.Flags.Where(flag => flag.Resolution.HasValue).ToList();
        var memberIds = Context.WorkspaceUsers.Select(member => (member.Workspace.Id, member.User.Id)).ToHashSet();
        var raisedEvents = Context.EventRecords.Count(record => record.EventKey == EventKeys.FlagRaised);
        var resolutionEvents = Context.EventRecords.Count(record => record.EventKey == EventKeys.FlagResolutionRecorded);

        openFlags.Select(flag => (flag.AutomationRuleId, flag.EntityType, flag.EntityId)).Should().OnlyHaveUniqueItems();
        Context.Flags.Should().OnlyContain(flag => flag.Name.Length <= 1024 && !string.IsNullOrWhiteSpace(flag.Description));
        Context.Flags.Should().OnlyContain(flag => flag.EntityType == EntityType.Task && flag.AutomationRuleId.HasValue);
        Context.Flags
            .Should()
            .OnlyContain(flag => Context.Tasks.Any(task => task.Id == flag.EntityId && task.WorkspaceId == flag.WorkspaceId));
        openFlags.Count(flag => flag.Name == "Overdue").Should().BeGreaterThanOrEqualTo(3);
        resolvedFlags.Should().Contain(flag => flag.Resolution == FlagResolutionType.Resolved);
        resolvedFlags.Should().Contain(flag => flag.Resolution == FlagResolutionType.Dismissed);
        resolvedFlags.Should().OnlyContain(flag => flag.IsDeleted && flag.ResolvedAt > flag.CreatedAt);
        resolvedFlags
            .Select(flag => (flag.WorkspaceId, flag.ResolvedByUserId!))
            .Should()
            .OnlyContain(resolver => memberIds.Contains(resolver));
        raisedEvents.Should().Be(Context.Flags.Count);
        resolutionEvents.Should().Be(resolvedFlags.Count);
    }

    [Fact]
    public void ScheduledActions_ShouldBeOnePendingAndOneCompletedDelayedDelete()
    {
        var now = Context.Now;
        var scheduledActions = Context.ScheduledAutomationActions;
        var pending = scheduledActions.Should().ContainSingle(action => action.Status == ScheduledAutomationActionStatus.Pending).Subject;
        var completed = scheduledActions.Should().ContainSingle(action => action.Status == ScheduledAutomationActionStatus.Completed).Subject;

        pending.ExecuteAt.Should().BeAfter(now);
        pending.Task.IsDeleted.Should().BeFalse();
        pending.ProcessedAt.Should().BeNull();
        completed.ExecuteAt.Should().BeBefore(now);
        completed.ProcessedAt.Should().BeOnOrAfter(completed.ExecuteAt).And.BeBefore(now);
        completed.Task.IsDeleted.Should().BeTrue();
        Context.EventRecords
            .Should()
            .ContainSingle(record => record.EventKey == EventKeys.EntityDeleted && record.SubjectId == completed.TaskId.ToString());

        foreach (var action in Context.ScheduledAutomationActions)
        {
            var message = action.TriggerContext!.RootElement.Deserialize<TaskChangedMessage>(JsonOptions.Default)!;
            var delay = action.ExecuteAt - action.CreatedAt;

            action.ActionType.Should().Be(AutomationActionType.DeleteTask);
            action.AutomationAction.Type.Should().Be(AutomationActionType.DeleteTask);
            action.ExpectedStatusId.Should().Be(action.Task.StatusId);
            action.OwnerId.Should().Be(action.AutomationRule.ExecutionUserId);
            delay.Should().Be(TimeSpan.FromDays(AutomationRuleCatalog.SpikeDeletionDelayDays));
            message.TaskId.Should().Be(action.TaskId);
            message.Changes
                .Should()
                .ContainSingle(change => change.Field == TaskChangeField.Status && change.NewValue == action.ExpectedStatusId.ToString());
        }
    }

    [Fact]
    public void AutomationTaskChanges_ShouldMatchTheirFieldTransitionEvents()
    {
        var priorityChanges = Context.AutomationOutcomes.Where(outcome => outcome.Kind == AutomationOutcomeKind.PriorityChange).ToList();
        var createdTasks = Context.AutomationOutcomes.Where(outcome => outcome.Kind == AutomationOutcomeKind.TaskCreation).ToList();

        priorityChanges.Should().NotBeEmpty();
        createdTasks.Should().NotBeEmpty();

        foreach (var outcome in priorityChanges)
        {
            var transition = Context.EventRecords.Single(record =>
                record.EventKey == EventKeys.EntityFieldTransitioned &&
                JsonUtils.ReadInt(record.Payload, "automationRunId") == outcome.Run.Id);
            var payload = transition.Payload.RootElement;

            transition.OriginType.Should().Be(EventOriginType.Automation);
            transition.ActorUserId.Should().Be(outcome.Run.AutomationRule.ExecutionUserId);
            transition.SubjectId.Should().Be(outcome.Task.Id.ToString());
            payload.GetProperty("field").GetString().Should().Be("priority");
            payload.GetProperty("newValue").GetString().Should().Be(outcome.Task.Priority.ToString());
            payload.GetProperty("automationRuleId").GetInt32().Should().Be(outcome.Run.AutomationRuleId);
        }

        foreach (var outcome in createdTasks)
        {
            var created = outcome.CreatedTask!;
            var relation = Context.TaskRelations.Single(item => item.TargetTask == created);

            relation.SourceTask.Should().Be(outcome.Task);
            Context.TaskBoardGroups.Should().ContainSingle(placement => placement.ProjectTask == created);
            Context.EventRecords.Should().ContainSingle(record =>
                record.EventKey == EventKeys.EntityCreated &&
                record.SubjectId == created.Id.ToString() &&
                record.OriginType == EventOriginType.Automation);
            JsonUtils.ReadInt(outcome.Result.Output, "createdTaskId").Should().Be(created.Id);
        }
    }

    [Fact]
    public void Invites_ShouldBeValidWithAKnownPendingCode()
    {
        var now = Context.Now;
        var invites = Context.WorkspaceInvites;
        var known = invites.Single(invite => invite.Code == WorkspaceInviteSeeder.KnownInviteCode);
        var memberEmails = Context.WorkspaceUsers
            .Where(member => member.Workspace.Id == known.WorkspaceId)
            .Select(member => member.User.Email)
            .ToHashSet();
        var isPending = (WorkspaceInvite invite) => invite.AcceptedAt == null && invite.ExpiresAt > now;

        invites.Select(invite => invite.Code).Should().OnlyHaveUniqueItems();
        invites.Should().OnlyContain(invite => InviteCodePattern().IsMatch(invite.Code));
        invites.Should().OnlyContain(invite => invite.Email == invite.Email.ToLowerInvariant());
        invites.Should().OnlyContain(invite => invite.ExpiresAt == invite.CreatedAt.AddDays(7));
        invites.Should().OnlyContain(invite => invite.InvitedByUserId == Context.Users[0].Id);
        invites.Count(isPending).Should().Be(2);
        invites.Should().ContainSingle(invite => invite.AcceptedAt == null && invite.ExpiresAt <= now);
        invites.Should().ContainSingle(invite => invite.AcceptedAt != null && invite.AcceptedAt < invite.ExpiresAt);
        isPending(known).Should().BeTrue();
        memberEmails.Should().NotContain(known.Email);
    }

    [Fact]
    public void BoardPlacements_ShouldBeOnePerBoardInTheTasksProject()
    {
        var placements = Context.TaskBoardGroups;
        var userDefinedBoards = Context.Boards.Where(board => board.BoardType == BoardType.UserDefined).ToList();

        placements
            .Select(placement => (placement.ProjectTask, placement.BoardGroup!.Board))
            .Should()
            .OnlyHaveUniqueItems();
        placements.Should().OnlyContain(placement => placement.BoardGroup!.Board!.Project == placement.ProjectTask!.Project);
        Context.Boards
            .GroupBy(board => board.Workspace)
            .Should()
            .OnlyContain(group => group.Select(board => board.Identifier).Distinct().Count() == group.Count());
        userDefinedBoards.Select(board => board.Name).Should().BeEquivalentTo("Bug triage", "On-call");

        foreach (var board in userDefinedBoards)
        {
            var columns = Context.BoardGroups.Where(group => group.Board == board).OrderBy(group => group.SortOrder).ToList();
            var boardPlacements = placements.Where(placement => columns.Contains(placement.BoardGroup!)).ToList();

            boardPlacements.Should().HaveCountGreaterThanOrEqualTo(4);
            Context.Tasks
                .Should()
                .Contain(task => task.Project == board.Project && !boardPlacements.Any(placement => placement.ProjectTask == task));

            foreach (var placement in boardPlacements)
            {
                var statusColumn = columns.FirstOrDefault(column => column.Status == placement.ProjectTask!.Status);

                placement.BoardGroup.Should().Be(statusColumn ?? columns[0]);
            }
        }
    }

    [Fact]
    public void ExportDefinitions_ShouldPassTheSaveHandlersValidation()
    {
        Context.ExportDefinitions.Should().HaveCount(2);
        Context.ExportDefinitions.Select(definition => (definition.WorkspaceId, definition.Name)).Should().OnlyHaveUniqueItems();

        foreach (var definition in Context.ExportDefinitions)
        {
            var model = definition.Definition.Deserialize<ExportDefinitionModel>(JsonOptions.Default)!;

            ExportDefinitionValidator.Validate(model).IsValid.Should().BeTrue(definition.Name);
            definition.RecordType.Should().Be(model.RecordType);
            definition.Format.Should().Be(model.Format);
            definition.OwnerId.Should().Be(Context.Users[0].Id);
        }

        Context.ExportDefinitions
            .Should()
            .Contain(definition => definition.Definition.RootElement.GetProperty("filter").ValueKind == JsonValueKind.Object);
    }

    private static bool IsKnownPermission(string permission) => NetptunePermissions.All.Contains(permission);

    private bool CreatedByAutomation(int taskId)
    {
        return Context.AutomationOutcomes.Any(outcome => outcome.CreatedTask?.Id == taskId);
    }

    private static AutomationTriggerRequest ToTriggerRequest(AutomationTriggerViewModel trigger)
    {
        return new AutomationTriggerRequest
        {
            Type = trigger.Type,
            Fields = trigger.Fields,
            ConditionGroup = trigger.ConditionGroup,
            DurationDays = trigger.DurationDays,
            TargetBranches = trigger.TargetBranches,
            IncludeDrafts = trigger.IncludeDrafts,
        };
    }

    private static AutomationActionRequest ToActionRequest(AutomationActionViewModel action)
    {
        var json = JsonSerializer.Serialize<AutomationActionFields>(action, JsonOptions.Default);

        return JsonSerializer.Deserialize<AutomationActionRequest>(json, JsonOptions.Default)!;
    }

    private static string Json(JsonDocument? document) => document?.RootElement.GetRawText() ?? "null";
}
