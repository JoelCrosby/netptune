using System.Text.Json;

using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Events;
using Netptune.Core.Events.Comments;
using Netptune.Core.Events.Tasks;
using Netptune.Core.Models.Activity;

namespace Netptune.SeedData.Events;

public static class SeedEvents
{
    public static EventRecord TaskCreated(
        SeedContext context,
        ProjectTask task,
        SeedEventScope scope,
        SeedEventOccurrence occurrence,
        EntityCreatedPayload payload)
    {
        var subject = new SeedEventSubject(task.WorkspaceId, EntityType.Task, task.Id);
        var references = ScopeReferences(scope);

        return Create(context, subject, EventKeys.EntityCreated, occurrence, payload, references);
    }

    public static EventRecord TaskFieldTransitioned(
        SeedContext context,
        ProjectTask task,
        SeedEventScope scope,
        SeedEventOccurrence occurrence,
        FieldTransitionedPayload payload)
    {
        var subject = new SeedEventSubject(task.WorkspaceId, EntityType.Task, task.Id);
        var references = ScopeReferences(scope);

        return Create(context, subject, EventKeys.EntityFieldTransitioned, occurrence, payload, references);
    }

    public static FieldTransitionedPayload StatusTransition(Status oldStatus, Status newStatus)
    {
        return new FieldTransitionedPayload
        {
            Field = TaskTransitionFields.For(TaskChangeField.Status),
            OldValue = oldStatus.Id.ToString(),
            NewValue = newStatus.Id.ToString(),
            OldCategory = oldStatus.Category.ToString(),
            NewCategory = newStatus.Category.ToString(),
        };
    }

    public static EventRecord SprintLifecycle(
        SeedContext context,
        Sprint sprint,
        SeedEventOccurrence occurrence,
        ScopeLifecyclePayload payload)
    {
        var subject = new SeedEventSubject(sprint.WorkspaceId, EntityType.Sprint, sprint.Id);
        var references = ScopeReferences(new SeedEventScope(sprint.ProjectId, null));

        return Create(context, subject, EventKeys.ScopeLifecycleTransitioned, occurrence, payload, references);
    }

    public static EventRecord SprintMemberChanged(
        SeedContext context,
        Sprint sprint,
        SeedEventOccurrence occurrence,
        ScopeMemberChangedPayload payload)
    {
        var subject = new SeedEventSubject(sprint.WorkspaceId, EntityType.Sprint, sprint.Id);
        var memberReference = new EventReference
        {
            Role = EventReferenceRoles.Member,
            EntityType = payload.MemberType,
            EntityId = payload.MemberId,
        };
        var projectReferences = ScopeReferences(new SeedEventScope(sprint.ProjectId, null));
        List<EventReference> references = [memberReference, ..projectReferences];

        return Create(context, subject, EventKeys.ScopeMemberChanged, occurrence, payload, references);
    }

    public static EventRecord CommentCreated(
        SeedContext context,
        Comment comment,
        IReadOnlyCollection<string> mentionedUserIds,
        EventOriginType originType = EventOriginType.User)
    {
        var eventContext = new CommentEventContext(comment.WorkspaceId, comment.EntityId, comment.Id);
        var request = CommentEvents.Create(eventContext, EventKeys.CommentCreated, mentionedUserIds);
        var subject = new SeedEventSubject(comment.WorkspaceId, EntityType.Task, comment.EntityId);
        var occurrence = new SeedEventOccurrence(comment.Owner!.Id, comment.CreatedAt, originType);
        var references = request.References.Select(reference => new EventReference
        {
            Role = reference.Role,
            EntityType = reference.EntityType,
            EntityId = reference.EntityId,
        });

        return Create(context, subject, request.EventKey, occurrence, request.Payload, references);
    }

    // Page handlers log through ActivityLogger rather than writing canonical events, so their ledger rows carry the
    // legacy key and the payload ActivityHandler builds for it. Pages have no ancestors, so the slugs stay null.
    public static EventRecord PageActivity(
        SeedContext context,
        Page page,
        ActivityType activityType,
        SeedEventOccurrence occurrence)
    {
        var subject = new SeedEventSubject(page.WorkspaceId, EntityType.Page, page.Id);
        var activity = new ActivityEvent
        {
            EntityType = EntityType.Page,
            EntityId = page.Id,
            WorkspaceId = page.WorkspaceId,
            UserId = occurrence.ActorUserId,
            Type = activityType,
            OccurredAt = occurrence.OccurredAt,
        };
        var payload = ActivityEventProjection.BuildPayload(activity, new ActivityAncestors());

        return Create(context, subject, EventKeys.EntityActivityRecorded, occurrence, payload, []);
    }

    public static EventRecord FlagRaised(SeedContext context, Flag flag, SeedEventOccurrence occurrence)
    {
        var subject = new SeedEventSubject(flag.WorkspaceId, EntityType.Task, flag.EntityId!.Value);
        var payload = new FlagRaisedPayload
        {
            FlagName = flag.Name,
            AutomationRuleId = flag.AutomationRuleId,
        };

        return Create(context, subject, EventKeys.FlagRaised, occurrence, payload, []);
    }

    public static EventRecord FlagResolutionRecorded(SeedContext context, Flag flag, SeedEventOccurrence occurrence)
    {
        var subject = new SeedEventSubject(flag.WorkspaceId, EntityType.Task, flag.EntityId!.Value);
        var payload = new FlagResolutionPayload
        {
            FlagId = flag.Id,
            FlagName = flag.Name,
            Resolution = flag.Resolution!.Value.ToString(),
            AutomationRuleId = flag.AutomationRuleId,
        };

        return Create(context, subject, EventKeys.FlagResolutionRecorded, occurrence, payload, []);
    }

    public static EventRecord TaskDeleted(SeedContext context, ProjectTask task, SeedEventOccurrence occurrence)
    {
        var subject = new SeedEventSubject(task.WorkspaceId, EntityType.Task, task.Id);
        var payload = new EntityDeletedPayload { Name = task.Name };

        return Create(context, subject, EventKeys.EntityDeleted, occurrence, payload, []);
    }

    public static EventRecord AutomationRuleAutoDisabled(
        SeedContext context,
        AutomationRule rule,
        SeedEventOccurrence occurrence)
    {
        var subject = new SeedEventSubject(rule.WorkspaceId, EntityType.AutomationRule, rule.Id);
        var payload = new AutomationRuleActivityMeta
        {
            Name = rule.Name,
            Reason = rule.AutoDisabledReason,
            CancelledScheduledActions = AutomationRuleActivityMeta.CancelledCount(0),
        };

        return Create(context, subject, EventKeys.AutomationRuleAutoDisabled, occurrence, payload, []);
    }

    // NotifyTaskAssigneesAction records its notification as a legacy activity row with this payload.
    public static EventRecord AutomationNotification(
        SeedContext context,
        ProjectTask task,
        AutomationRule rule,
        string message,
        SeedEventOccurrence occurrence)
    {
        var subject = new SeedEventSubject(task.WorkspaceId, EntityType.Task, task.Id);
        var payload = new Dictionary<string, object?>
        {
            ["activityType"] = (int)ActivityType.AutomationNotification,
            ["workspaceSlug"] = task.Workspace!.Slug,
            ["projectSlug"] = task.Project?.Key,
            ["automationRuleId"] = rule.Id,
            ["automationRuleName"] = rule.Name,
            ["message"] = message,
        };
        var references = ScopeReferences(new SeedEventScope(task.ProjectId!.Value, null));

        return Create(context, subject, EventKeys.EntityActivityRecorded, occurrence, payload, references);
    }

    public static SprintCommitmentMember CommitmentMember(ProjectTask task, Status status)
    {
        return new SprintCommitmentMember
        {
            TaskId = task.Id,
            StatusId = status.Id,
            StatusCategory = status.Category.ToString(),
            EstimateType = task.EstimateType?.ToString(),
            EstimateValue = task.EstimateValue,
        };
    }

    private static List<EventReference> ScopeReferences(SeedEventScope scope)
    {
        var references = new List<EventReference>
        {
            ScopeReference(EntityType.Project, scope.ProjectId),
        };

        if (scope.SprintId.HasValue)
        {
            references.Add(ScopeReference(EntityType.Sprint, scope.SprintId.Value));
        }

        return references;
    }

    private static EventReference ScopeReference(EntityType entityType, int entityId)
    {
        return new EventReference
        {
            Role = EventReferenceRoles.Scope,
            EntityType = EventEntityTypes.From(entityType),
            EntityId = entityId.ToString(),
        };
    }

    private static EventRecord Create<TPayload>(
        SeedContext context,
        SeedEventSubject subject,
        string eventKey,
        SeedEventOccurrence occurrence,
        TPayload payload,
        IEnumerable<EventReference> references)
        where TPayload : class
    {
        var document = JsonSerializer.SerializeToDocument(payload, JsonOptions.Default);

        return Create(context, subject, eventKey, occurrence, document, references);
    }

    private static EventRecord Create(
        SeedContext context,
        SeedEventSubject subject,
        string eventKey,
        SeedEventOccurrence occurrence,
        JsonDocument payload,
        IEnumerable<EventReference> references)
    {
        var subjectType = EventEntityTypes.From(subject.EntityType);
        var subjectId = subject.EntityId.ToString();
        var record = new EventRecord
        {
            EventId = context.NextEventId($"{subject.WorkspaceId}/{subjectType}/{subjectId}/{eventKey}"),
            WorkspaceId = subject.WorkspaceId,
            EventKey = eventKey,
            SubjectType = subjectType,
            SubjectId = subjectId,
            OccurredAt = occurrence.OccurredAt,
            RecordedAt = occurrence.OccurredAt,
            ActorUserId = occurrence.ActorUserId,
            OriginType = occurrence.OriginType,
            RetentionClass = EventKeys.RetentionFor(eventKey),
            Payload = payload,
        };

        foreach (var reference in references)
        {
            record.References.Add(reference with { EventRecord = record });
        }

        return record;
    }
}
