using Microsoft.Extensions.Logging;

using Netptune.Ai.Execution.ChangeHandlers;
using Netptune.Ai.Tools;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Services;
using Netptune.Core.Services.Ai;
using Netptune.Core.UnitOfWork;

namespace Netptune.Ai.Execution;

public sealed class AiChangeSetApplier : IAiChangeSetApplier
{
    private static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(15);

    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IIdentityService Identity;
    private readonly IAiToolRegistry Tools;
    private readonly IAiExecutionContext AiExecution;
    private readonly IAiCancellationRegistry Cancellations;
    private readonly ILogger<AiChangeSetApplier> Logger;
    private readonly Dictionary<string, IAiChangeHandler> HandlersByToolName;

    public AiChangeSetApplier(
        INetptuneUnitOfWork unitOfWork,
        IIdentityService identity,
        IAiToolRegistry tools,
        IAiExecutionContext aiExecution,
        IAiCancellationRegistry cancellations,
        ILogger<AiChangeSetApplier> logger,
        IEnumerable<IAiChangeHandler> handlers)
    {
        UnitOfWork = unitOfWork;
        Identity = identity;
        Tools = tools;
        AiExecution = aiExecution;
        Cancellations = cancellations;
        Logger = logger;
        HandlersByToolName = handlers.ToDictionary(handler => handler.ToolName, StringComparer.Ordinal);
    }

    public Task<AiApplyResult?> Apply(
        Guid changeSetId,
        ApplyAiChangeSetRequest request,
        Func<AiApplyProgress, Task>? onProgress,
        CancellationToken cancellationToken)
    {
        return WithClaim(
            changeSetId,
            () => ApplyClaimed(changeSetId, request, onProgress, cancellationToken),
            cancellationToken);
    }

    public Task<AiApplyResult?> Undo(Guid changeSetId, CancellationToken cancellationToken)
    {
        return WithClaim(changeSetId, () => UndoClaimed(changeSetId, cancellationToken), cancellationToken);
    }

    public Task<AiApplyResult?> RetryFailed(Guid changeSetId, CancellationToken cancellationToken)
    {
        return WithClaim(changeSetId, () => RetryClaimed(changeSetId, cancellationToken), cancellationToken);
    }

    private async Task<string> ResolveAgentName(AiChangeSet changeSet, CancellationToken cancellationToken)
    {
        var conversation = await UnitOfWork.AiConversations.GetAsync(
            changeSet.ConversationId,
            true,
            cancellationToken);

        return conversation?.Model ?? "assistant";
    }

    private async Task<AiApplyResult?> WithClaim(
        Guid changeSetId,
        Func<Task<AiApplyResult?>> run,
        CancellationToken cancellationToken)
    {
        var userId = Identity.GetCurrentUserId();
        var workspaceId = await Identity.GetWorkspaceId();
        var claimedUntil = DateTime.UtcNow.Add(ClaimLease);
        var isClaimed = await UnitOfWork.AiChangeSets.TryClaim(
            changeSetId,
            userId,
            workspaceId,
            claimedUntil,
            cancellationToken);

        if (!isClaimed)
        {
            var changeSet = await UnitOfWork.AiChangeSets.GetOwned(changeSetId, userId, workspaceId, cancellationToken);

            if (changeSet is null)
            {
                return null;
            }

            throw new InvalidOperationException(AppText.AiChangeErrorChangeSetBusy);
        }

        try
        {
            return await run();
        }
        finally
        {
            await UnitOfWork.AiChangeSets.Release(changeSetId, CancellationToken.None);
        }
    }

    private async Task<AiApplyResult?> ApplyClaimed(
        Guid changeSetId,
        ApplyAiChangeSetRequest request,
        Func<AiApplyProgress, Task>? onProgress,
        CancellationToken cancellationToken)
    {
        var userId = Identity.GetCurrentUserId();
        var workspaceId = await Identity.GetWorkspaceId();
        var workspaceKey = Identity.GetWorkspaceKey();
        var changeSet = await UnitOfWork.AiChangeSets.GetOwned(changeSetId, userId, workspaceId, cancellationToken);

        if (changeSet is null)
        {
            return null;
        }

        var workspace = await UnitOfWork.Workspaces.GetAsync(workspaceId, true, cancellationToken);
        var isAssistantEnabled = workspace?.AssistantEnabled ?? false;

        if (!isAssistantEnabled)
        {
            throw new InvalidOperationException(AppText.AiErrorAssistantTurnedOff);
        }

        var isPending = changeSet.Status == AiChangeSetStatus.Pending;

        if (!isPending)
        {
            throw new InvalidOperationException(AppText.AiChangeErrorOnlyPendingChangeSetCanApplied);
        }

        var changes = await UnitOfWork.AiChangeSets.GetChanges(changeSet.Id, cancellationToken);
        var selected = SelectChanges(changes, request.ChangeIds);
        var membership = await UnitOfWork.WorkspaceUsers.GetUserPermissions(
            userId,
            workspaceKey,
            cancellationToken: cancellationToken);

        if (membership is null)
        {
            throw new InvalidOperationException(AppText.AiErrorNotWorkspaceMember);
        }

        var permissions = membership.Permissions.ToHashSet(StringComparer.Ordinal);
        var missingPermission = selected.Any(change => !HasPermission(change, permissions));

        if (missingPermission)
        {
            throw new UnauthorizedAccessException(AppText.AiChangeErrorYouDoNotPermissionApplyChanges);
        }

        var results = new List<AiAppliedChangeResult>();
        var resolvedRefs = new Dictionary<string, int>(StringComparer.Ordinal);
        var agent = await ResolveAgentName(changeSet, cancellationToken);
        var ordered = OrderByDependency(selected);

        using var applyCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var registration = Cancellations.Register(changeSet.Id, applyCancellation);

        await Report(onProgress, AiApplyProgress.Started(ordered.Count));

        using (AiExecution.Begin(agent, changeSet.CorrelationId))
        {
            await ApplyEach(changeSet, ordered, results, resolvedRefs, onProgress, applyCancellation.Token);
        }

        StopRemaining(ordered, results);
        MarkUnselected(changes, selected);

        changeSet.Status = ResolveStatus(results);
        changeSet.AppliedAt = DateTime.UtcNow;

        await UnitOfWork.CompleteAsync(CancellationToken.None);
        await RecordSafely(() => RecordOutcome(changeSet, ordered, results, CancellationToken.None), "applied");

        return new AiApplyResult
        {
            ChangeSetId = changeSet.Id,
            Status = changeSet.Status,
            Results = results,
            ChangedScopes = AiChangeScopes.For(changes, results),
        };
    }

    private async Task ApplyEach(
        AiChangeSet changeSet,
        List<AiProposedChange> ordered,
        List<AiAppliedChangeResult> results,
        Dictionary<string, int> resolvedRefs,
        Func<AiApplyProgress, Task>? onProgress,
        CancellationToken cancellationToken)
    {
        foreach (var change in ordered)
        {
            var wasStopped = cancellationToken.IsCancellationRequested;

            if (wasStopped)
            {
                return;
            }

            await Report(onProgress, AiApplyProgress.ChangeStarted(change.Id, results.Count, ordered.Count));

            var result = await ApplyOrSkip(change, ordered, resolvedRefs, cancellationToken);

            // A change interrupted part way through is left for StopRemaining to account for,
            // which is the only honest thing to say about work that never finished.
            if (result is null)
            {
                return;
            }

            results.Add(result);

            await RecordProgress(changeSet, result);
            await Report(onProgress, AiApplyProgress.ChangeCompleted(result, results.Count, ordered.Count));
        }
    }

    // Each outcome is saved as it lands, so what already happened stays recorded when a later change
    // fails or the run is stopped, and a second apply cannot run those changes again.
    private async Task RecordProgress(AiChangeSet changeSet, AiAppliedChangeResult result)
    {
        var isFirstApplied = result.Status == AiChangeApplyStatus.Applied && !changeSet.AppliedAt.HasValue;

        if (isFirstApplied)
        {
            changeSet.Status = AiChangeSetStatus.PartiallyApplied;
            changeSet.AppliedAt = DateTime.UtcNow;
        }

        await UnitOfWork.CompleteAsync(CancellationToken.None);
    }

    // The transcript is saved on its own, so a message that cannot be written does not take the change
    // statuses down with it.
    private async Task RecordSafely(Func<Task> record, string outcome)
    {
        try
        {
            await record();
            await UnitOfWork.CompleteAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.LogWarning(exception, "The {Outcome} change set could not be recorded in the conversation", outcome);

            UnitOfWork.DiscardUnsavedChanges();
        }
    }

    private async Task<AiAppliedChangeResult?> ApplyOrSkip(
        AiProposedChange change,
        IReadOnlyList<AiProposedChange> batch,
        Dictionary<string, int> resolvedRefs,
        CancellationToken cancellationToken)
    {
        var blocker = FindUnmetReference(change, resolvedRefs);

        if (blocker is not null)
        {
            return SkipChange(change, blocker);
        }

        try
        {
            return await ApplyChange(change, batch, resolvedRefs, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static void StopRemaining(List<AiProposedChange> ordered, List<AiAppliedChangeResult> results)
    {
        var error = AppText.AiChangeErrorStoppedBeforeChangeApplied;

        var ran = results.Select(result => result.ChangeId).ToHashSet();
        var remaining = ordered.Where(change => !ran.Contains(change.Id)).ToList();

        foreach (var change in remaining)
        {
            change.ApplyStatus = AiChangeApplyStatus.Failed;
            change.ApplyError = error;

            results.Add(new AiAppliedChangeResult
            {
                ChangeId = change.Id,
                EntityType = change.EntityType,
                Status = AiChangeApplyStatus.Failed,
                Error = error,
            });
        }
    }

    private static Task Report(Func<AiApplyProgress, Task>? onProgress, AiApplyProgress progress)
    {
        return onProgress is null ? Task.CompletedTask : onProgress(progress);
    }

    private async Task RecordOutcome(
        AiChangeSet changeSet,
        List<AiProposedChange> applied,
        List<AiAppliedChangeResult> results,
        CancellationToken cancellationToken)
    {
        var summary = await DescribeOutcome(applied, results, cancellationToken);
        await AppendUserMessage(changeSet, summary, cancellationToken);
    }

    // The assistant reads its own transcript on the next turn, so what was applied or reverted has to
    // land there as a message rather than only in the change set.
    private async Task AppendUserMessage(
        AiChangeSet changeSet,
        string summary,
        CancellationToken cancellationToken)
    {
        var conversation = await UnitOfWork.AiConversations.GetAsync(
            changeSet.ConversationId,
            true,
            cancellationToken);

        if (conversation is null)
        {
            return;
        }

        var content = AiMessageContent.FromChatMessage(new AiChatMessage
        {
            Role = AiMessageRole.User,
            Text = summary,
        });

        var sequence = await UnitOfWork.AiConversations.GetNextSequence(conversation.Id, cancellationToken);
        var record = new AiMessage
        {
            ConversationId = conversation.Id,
            Sequence = sequence,
            Role = AiMessageRole.User,
            Content = content.ToJsonDocument(),
            Provider = conversation.Provider,
            Model = conversation.Model,
            Status = AiMessageStatus.Complete,
            CreatedAt = DateTime.UtcNow,
        };

        await UnitOfWork.AiConversations.AddMessage(record, cancellationToken);

        conversation.MessageCount += 1;
        conversation.LastMessageAt = record.CreatedAt;
    }

    private async Task<string> DescribeOutcome(
        List<AiProposedChange> applied,
        List<AiAppliedChangeResult> results,
        CancellationToken cancellationToken)
    {
        var byChangeId = applied.ToDictionary(change => change.Id);
        var appliedResults = results.Where(result => result.Status == AiChangeApplyStatus.Applied).ToList();
        var systemIds = await ReadTaskSystemIds(appliedResults, byChangeId, cancellationToken);
        var lines = new List<string>();

        foreach (var result in results)
        {
            var change = byChangeId[result.ChangeId];
            var identifier = DescribeIdentifier(result, change, systemIds);

            lines.Add($"- {change.Summary}: {result.Status.ToString().ToLowerInvariant()}{identifier}");
        }

        var outcome = string.Join("\n", lines);
        var guidance = "Use these ids for any follow-up work rather than searching for them.";

        return $"{AiChangeSetSummary.AppliedPrefix} {guidance}\n{outcome}";
    }

    private static string DescribeIdentifier(
        AiAppliedChangeResult result,
        AiProposedChange change,
        IReadOnlyDictionary<int, string> systemIds)
    {
        var isApplied = result.Status == AiChangeApplyStatus.Applied;

        if (!isApplied)
        {
            return result.Error is null ? string.Empty : $" ({result.Error})";
        }

        var entityId = result.AppliedEntityId ?? change.EntityId;

        if (!entityId.HasValue)
        {
            return string.Empty;
        }

        var hasSystemId = systemIds.TryGetValue(entityId.Value, out var systemId);

        return hasSystemId ? $" ({systemId}, id {entityId})" : $" ({change.EntityType} id {entityId})";
    }

    private async Task<Dictionary<int, string>> ReadTaskSystemIds(
        List<AiAppliedChangeResult> results,
        IReadOnlyDictionary<long, AiProposedChange> byChangeId,
        CancellationToken cancellationToken)
    {
        var taskIds = results
            .Where(result => string.Equals(byChangeId[result.ChangeId].EntityType, "task", StringComparison.Ordinal))
            .Select(result => result.AppliedEntityId ?? byChangeId[result.ChangeId].EntityId)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        if (taskIds.Count == 0)
        {
            return [];
        }

        var models = await UnitOfWork.Tasks.GetTaskViewModels(taskIds, cancellationToken);

        return models.ToDictionary(model => model.Id, model => model.SystemId);
    }

    private static List<AiProposedChange> OrderByDependency(List<AiProposedChange> changes)
    {
        var byRefKey = changes
            .Where(change => change.RefKey is not null)
            .GroupBy(change => change.RefKey!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var ordered = new List<AiProposedChange>();
        var placed = new HashSet<long>();
        var placing = new HashSet<long>();

        foreach (var change in changes)
        {
            Place(change, byRefKey, ordered, placed, placing);
        }

        return ordered;
    }

    private static void Place(
        AiProposedChange change,
        IReadOnlyDictionary<string, AiProposedChange> byRefKey,
        List<AiProposedChange> ordered,
        HashSet<long> placed,
        HashSet<long> placing)
    {
        var isSettled = placed.Contains(change.Id) || !placing.Add(change.Id);

        if (isSettled)
        {
            return;
        }

        foreach (var reference in AiChangePayload.ReadReferences(change.Payload.RootElement))
        {
            var isKnown = byRefKey.TryGetValue(reference, out var prerequisite);

            if (isKnown)
            {
                Place(prerequisite!, byRefKey, ordered, placed, placing);
            }
        }

        placing.Remove(change.Id);
        placed.Add(change.Id);
        ordered.Add(change);
    }

    private static string? FindUnmetReference(
        AiProposedChange change,
        IReadOnlyDictionary<string, int> resolvedRefs)
    {
        return AiChangePayload
            .ReadReferences(change.Payload.RootElement)
            .FirstOrDefault(reference => !resolvedRefs.ContainsKey(reference));
    }

    private static string StillReferencedMessage => AppText.AiChangeErrorKeptBecauseChangeDependsCouldNotUndone;

    // A failed change that still produced an entity got part of the way, and running it again would make
    // a second one.
    private static bool IsRetryable(AiProposedChange change)
    {
        var hasFailed = change.ApplyStatus == AiChangeApplyStatus.Failed && !change.AppliedEntityId.HasValue;

        return hasFailed || IsSkippedForReference(change);
    }

    private static bool IsSkippedForReference(AiProposedChange change)
    {
        var isSkipped = change.ApplyStatus == AiChangeApplyStatus.Skipped;
        var hasSkipReason = change.ApplyError is not null;

        return isSkipped && hasSkipReason;
    }

    private static AiAppliedChangeResult SkipChange(AiProposedChange change, string reference)
    {
        var error = Localized.Format(AppText.AiChangeErrorSkippedForReference, reference);

        change.ApplyStatus = AiChangeApplyStatus.Skipped;
        change.ApplyError = error;

        return new AiAppliedChangeResult
        {
            ChangeId = change.Id,
            EntityType = change.EntityType,
            Status = AiChangeApplyStatus.Skipped,
            Error = error,
        };
    }

    private static List<AiProposedChange> SelectChanges(List<AiProposedChange> changes, List<long> changeIds)
    {
        var isExplicitSelection = changeIds.Count > 0;

        if (!isExplicitSelection)
        {
            return changes.Where(change => change.ValidationStatus == AiChangeValidationStatus.Valid).ToList();
        }

        var selectedIds = changeIds.ToHashSet();

        return changes
            .Where(change => selectedIds.Contains(change.Id))
            .Where(change => change.ValidationStatus == AiChangeValidationStatus.Valid)
            .ToList();
    }

    private bool HasPermission(AiProposedChange change, IReadOnlySet<string> permissions)
    {
        var tool = Tools.FindProposer(change.ToolName);

        if (tool is null)
        {
            return false;
        }

        var required = tool.GetChangePermissions(change.ToolName, change.Payload.RootElement);

        return required.All(permissions.Contains);
    }

    private static void MarkUnselected(List<AiProposedChange> changes, List<AiProposedChange> selected)
    {
        var selectedIds = selected.Select(change => change.Id).ToHashSet();

        foreach (var change in changes)
        {
            var wasSelected = selectedIds.Contains(change.Id);

            if (wasSelected)
            {
                continue;
            }

            change.ApplyStatus = AiChangeApplyStatus.Skipped;
        }
    }

    private static AiChangeSetStatus ResolveStatus(List<AiAppliedChangeResult> results)
    {
        var applied = results.Count(result => result.Status == AiChangeApplyStatus.Applied);
        var everythingApplied = applied == results.Count;

        if (everythingApplied)
        {
            return AiChangeSetStatus.Applied;
        }

        return applied == 0 ? AiChangeSetStatus.Pending : AiChangeSetStatus.PartiallyApplied;
    }

    private async Task<AiAppliedChangeResult> ApplyChange(
        AiProposedChange change,
        IReadOnlyList<AiProposedChange> batch,
        Dictionary<string, int> resolvedRefs,
        CancellationToken cancellationToken)
    {
        try
        {
            var handler = ResolveHandler(change.ToolName);

            if (handler is null)
            {
                var error = Localized.Format(AppText.AiChangeErrorNoHandlerRegistered, change.ToolName);
                var unsupported = AiChangePayload.Failure(change, error);

                change.ApplyStatus = unsupported.Status;
                change.ApplyError = unsupported.Error;

                return unsupported;
            }

            var applyContext = new AiChangeApplyContext
            {
                Change = change,
                ResolvedRefs = resolvedRefs,
                Batch = batch,
            };

            await CaptureUndo(handler, applyContext, cancellationToken);

            var outcome = await handler.Apply(applyContext, cancellationToken);

            change.ApplyStatus = outcome.Status;
            change.ApplyError = outcome.Error;
            change.AppliedEntityId = outcome.AppliedEntityId;

            await CaptureApplied(handler, applyContext, cancellationToken);

            var hasRef = change.RefKey is not null && outcome.AppliedEntityId.HasValue;

            if (hasRef)
            {
                resolvedRefs[change.RefKey!] = outcome.AppliedEntityId!.Value;
            }

            return outcome;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.LogWarning(exception, "The {Tool} change could not be applied", change.ToolName);

            UnitOfWork.DiscardUnsavedChanges();

            var error = AppText.AiChangeErrorChangeFailedUnexpectedly;

            change.ApplyStatus = AiChangeApplyStatus.Failed;
            change.ApplyError = error;

            return new AiAppliedChangeResult
            {
                ChangeId = change.Id,
                EntityType = change.EntityType,
                Status = AiChangeApplyStatus.Failed,
                Error = error,
            };
        }
    }

    private IAiChangeHandler? ResolveHandler(string toolName)
    {
        var found = HandlersByToolName.TryGetValue(toolName, out var handler);

        return found ? handler : null;
    }

    // The prior state only exists until the change lands, so it is read first and stored with the
    // change. A handler that cannot be undone stores nothing.
    private async Task CaptureUndo(
        IAiChangeHandler handler,
        AiChangeApplyContext context,
        CancellationToken cancellationToken)
    {
        if (handler is not IAiChangeUndoHandler undoHandler)
        {
            return;
        }

        try
        {
            context.Change.UndoPayload = await undoHandler.Capture(context, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.LogWarning(exception, "The undo snapshot for {Tool} could not be captured", handler.ToolName);
        }
    }

    private async Task CaptureApplied(
        IAiChangeHandler handler,
        AiChangeApplyContext context,
        CancellationToken cancellationToken)
    {
        if (handler is not IAiChangeUndoHandler undoHandler)
        {
            return;
        }

        var change = context.Change;
        var hasSnapshot = change.ApplyStatus == AiChangeApplyStatus.Applied && change.UndoPayload is not null;

        if (!hasSnapshot)
        {
            return;
        }

        try
        {
            change.UndoPayload = await undoHandler.CaptureApplied(context, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.LogWarning(exception, "The applied state for {Tool} could not be captured", handler.ToolName);
        }
    }

    private async Task<AiApplyResult?> UndoClaimed(Guid changeSetId, CancellationToken cancellationToken)
    {
        var userId = Identity.GetCurrentUserId();
        var workspaceId = await Identity.GetWorkspaceId();
        var workspaceKey = Identity.GetWorkspaceKey();
        var changeSet = await UnitOfWork.AiChangeSets.GetOwned(changeSetId, userId, workspaceId, cancellationToken);

        if (changeSet is null)
        {
            return null;
        }

        var workspace = await UnitOfWork.Workspaces.GetAsync(workspaceId, true, cancellationToken);
        var isAssistantEnabled = workspace?.AssistantEnabled ?? false;

        if (!isAssistantEnabled)
        {
            throw new InvalidOperationException(AppText.AiErrorAssistantTurnedOff);
        }

        var wasApplied = changeSet.AppliedAt.HasValue;

        if (!wasApplied)
        {
            throw new InvalidOperationException(AppText.AiChangeErrorOnlyAppliedChangeSetCanUndone);
        }

        var changes = await UnitOfWork.AiChangeSets.GetChanges(changeSet.Id, cancellationToken);
        var undoable = changes
            .Where(change => change.ApplyStatus == AiChangeApplyStatus.Applied)
            .Where(change => !change.UndoneAt.HasValue)
            .ToList();

        if (undoable.Count == 0)
        {
            throw new InvalidOperationException(AppText.AiChangeErrorNothingLeftUndoChangeSet);
        }

        var membership = await UnitOfWork.WorkspaceUsers.GetUserPermissions(
            userId,
            workspaceKey,
            cancellationToken: cancellationToken);

        if (membership is null)
        {
            throw new InvalidOperationException(AppText.AiErrorNotWorkspaceMember);
        }

        var permissions = membership.Permissions.ToHashSet(StringComparer.Ordinal);
        var missingPermission = undoable.Any(change => !CanUndo(change, permissions));

        if (missingPermission)
        {
            throw new UnauthorizedAccessException(AppText.AiChangeErrorYouDoNotPermissionUndoChanges);
        }

        var agent = await ResolveAgentName(changeSet, cancellationToken);
        var results = new List<AiAppliedChangeResult>();

        using (AiExecution.Begin(agent, changeSet.CorrelationId))
        {
            var stillReferenced = new HashSet<string>(StringComparer.Ordinal);

            foreach (var change in OrderByDependency(undoable).AsEnumerable().Reverse())
            {
                var isStillReferenced = change.RefKey is not null && stillReferenced.Contains(change.RefKey);
                var result = isStillReferenced
                    ? AiChangePayload.Failure(change, StillReferencedMessage)
                    : await UndoChange(change, cancellationToken);
                var undoFailed = result.Status != AiChangeApplyStatus.Applied;

                if (undoFailed)
                {
                    stillReferenced.UnionWith(AiChangePayload.ReadReferences(change.Payload.RootElement));
                }

                results.Add(result);

                await UnitOfWork.CompleteAsync(CancellationToken.None);
            }
        }

        var undoneEverything = changes
            .Where(change => change.ApplyStatus == AiChangeApplyStatus.Applied)
            .All(change => change.UndoneAt.HasValue);

        if (undoneEverything)
        {
            changeSet.UndoneAt = DateTime.UtcNow;
        }

        await UnitOfWork.CompleteAsync(CancellationToken.None);
        await RecordSafely(() => RecordUndo(changeSet, results, CancellationToken.None), "undone");

        return new AiApplyResult
        {
            ChangeSetId = changeSet.Id,
            Status = changeSet.Status,
            Results = results,
            ChangedScopes = AiChangeScopes.For(changes, results),
        };
    }

    private async Task<AiAppliedChangeResult> UndoChange(
        AiProposedChange change,
        CancellationToken cancellationToken)
    {
        try
        {
            var handler = ResolveHandler(change.ToolName) as IAiChangeUndoHandler;

            if (handler is null)
            {
                var error = Localized.Format(AppText.AiChangeErrorChangeCannotUndone, change.ToolName);

                return AiChangePayload.Failure(change, error);
            }

            var outcome = await handler.Revert(new AiChangeUndoContext { Change = change }, cancellationToken);
            var isUndone = outcome.Status == AiChangeApplyStatus.Applied;

            if (isUndone)
            {
                change.UndoneAt = DateTime.UtcNow;
            }

            return outcome;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.LogWarning(exception, "The {Tool} change could not be undone", change.ToolName);

            UnitOfWork.DiscardUnsavedChanges();

            return AiChangePayload.Failure(change, AppText.AiChangeErrorUndoFailedUnexpectedly);
        }
    }

    private bool CanUndo(AiProposedChange change, IReadOnlySet<string> permissions)
    {
        var handler = ResolveHandler(change.ToolName) as IAiChangeUndoHandler;

        if (handler is null)
        {
            return true;
        }

        var undoPermissions = handler.GetUndoPermissions(change.Payload.RootElement);

        return undoPermissions.All(permissions.Contains);
    }

    private async Task RecordUndo(
        AiChangeSet changeSet,
        List<AiAppliedChangeResult> results,
        CancellationToken cancellationToken)
    {
        var undone = results.Count(result => result.Status == AiChangeApplyStatus.Applied);
        var failed = results.Count - undone;
        var tail = failed == 0 ? string.Empty : $" {failed} could not be undone and are still in place.";
        var summary = $"{AiChangeSetSummary.UndonePrefix} {undone} of {results.Count} changes were reverted.{tail}";

        await AppendUserMessage(changeSet, summary, cancellationToken);
    }

    private async Task<AiApplyResult?> RetryClaimed(Guid changeSetId, CancellationToken cancellationToken)
    {
        var userId = Identity.GetCurrentUserId();
        var workspaceId = await Identity.GetWorkspaceId();
        var workspaceKey = Identity.GetWorkspaceKey();
        var changeSet = await UnitOfWork.AiChangeSets.GetOwned(changeSetId, userId, workspaceId, cancellationToken);

        if (changeSet is null)
        {
            return null;
        }

        var workspace = await UnitOfWork.Workspaces.GetAsync(workspaceId, true, cancellationToken);
        var isAssistantEnabled = workspace?.AssistantEnabled ?? false;

        if (!isAssistantEnabled)
        {
            throw new InvalidOperationException(AppText.AiErrorAssistantTurnedOff);
        }

        var wasApplied = changeSet.AppliedAt.HasValue;

        if (!wasApplied)
        {
            throw new InvalidOperationException(AppText.AiChangeErrorOnlyAppliedChangeSetFailedChangesRetry);
        }

        var isUndone = changeSet.UndoneAt.HasValue;

        if (isUndone)
        {
            throw new InvalidOperationException(AppText.AiChangeErrorUndoneChangeSetCannotAppliedAgain);
        }

        var changes = await UnitOfWork.AiChangeSets.GetChanges(changeSet.Id, cancellationToken);
        var retryable = changes.Where(IsRetryable).ToList();

        if (retryable.Count == 0)
        {
            throw new InvalidOperationException(AppText.AiChangeErrorNothingLeftRetryChangeSet);
        }

        var membership = await UnitOfWork.WorkspaceUsers.GetUserPermissions(
            userId,
            workspaceKey,
            cancellationToken: cancellationToken);

        if (membership is null)
        {
            throw new InvalidOperationException(AppText.AiErrorNotWorkspaceMember);
        }

        var permissions = membership.Permissions.ToHashSet(StringComparer.Ordinal);
        var missingPermission = retryable.Any(change => !HasPermission(change, permissions));

        if (missingPermission)
        {
            throw new UnauthorizedAccessException(AppText.AiChangeErrorYouDoNotPermissionApplyChanges);
        }

        var resolvedRefs = ReadResolvedRefs(changes);
        var agent = await ResolveAgentName(changeSet, cancellationToken);
        var ordered = OrderByDependency(retryable);
        var results = new List<AiAppliedChangeResult>();

        using (AiExecution.Begin(agent, changeSet.CorrelationId))
        {
            foreach (var change in ordered)
            {
                var blocker = FindUnmetReference(change, resolvedRefs);
                var result = blocker is null
                    ? await ApplyChange(change, ordered, resolvedRefs, cancellationToken)
                    : SkipChange(change, blocker);

                results.Add(result);

                await UnitOfWork.CompleteAsync(CancellationToken.None);
            }
        }

        changeSet.Status = ResolveRetriedStatus(changes);

        await UnitOfWork.CompleteAsync(CancellationToken.None);
        await RecordSafely(() => RecordOutcome(changeSet, ordered, results, CancellationToken.None), "retried");

        return new AiApplyResult
        {
            ChangeSetId = changeSet.Id,
            Status = changeSet.Status,
            Results = results,
            ChangedScopes = AiChangeScopes.For(changes, results),
        };
    }

    private static Dictionary<string, int> ReadResolvedRefs(List<AiProposedChange> changes)
    {
        var resolved = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var change in changes)
        {
            var isResolved = change.RefKey is not null
                && change.ApplyStatus == AiChangeApplyStatus.Applied
                && change.AppliedEntityId.HasValue;

            if (isResolved)
            {
                resolved[change.RefKey!] = change.AppliedEntityId!.Value;
            }
        }

        return resolved;
    }

    private static AiChangeSetStatus ResolveRetriedStatus(List<AiProposedChange> changes)
    {
        var touched = changes
            .Where(change => change.ApplyStatus != AiChangeApplyStatus.Skipped)
            .ToList();

        var applied = touched.Count(change => change.ApplyStatus == AiChangeApplyStatus.Applied);
        var everythingApplied = touched.Count > 0 && applied == touched.Count;

        if (everythingApplied)
        {
            return AiChangeSetStatus.Applied;
        }

        return applied == 0 ? AiChangeSetStatus.Pending : AiChangeSetStatus.PartiallyApplied;
    }
}
