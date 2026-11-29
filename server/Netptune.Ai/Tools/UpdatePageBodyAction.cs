using System.Text.Json;

using Mediator;

using Netptune.Ai.Execution;
using Netptune.Core.Authorization;
using Netptune.Core.Enums;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Models.Pages;
using Netptune.Core.Services.Ai;
using Netptune.Handlers.Pages.Queries;

namespace Netptune.Ai.Tools;

public sealed class UpdatePageBodyAction : IAiToolAction
{
    public const string Change = "propose_update_page_body";

    private readonly IMediator Mediator;
    private readonly IAiChangeSetBuilder ChangeSet;

    public UpdatePageBodyAction(IMediator mediator, IAiChangeSetBuilder changeSet)
    {
        Mediator = mediator;
        ChangeSet = changeSet;
    }

    public string ChangeName => Change;

    public IReadOnlySet<string> RequiredPermissions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { NetptunePermissions.Pages.Update };

    public async Task<AiToolExecution> Execute(JsonElement arguments, CancellationToken cancellationToken)
    {
        var pageId = AiToolSchema.GetInt(arguments, "pageId");

        if (!pageId.HasValue)
        {
            return AiToolExecution.Failed("A pageId is required.");
        }

        var tree = await AiPageLookup.Tree(Mediator, cancellationToken);
        var node = tree.FirstOrDefault(candidate => candidate.Id == pageId.Value);

        if (node is null)
        {
            return AiToolExecution.Failed($"Page {pageId} is not in this workspace.");
        }

        if (node.Kind == PageKind.Folder)
        {
            return AiToolExecution.Failed("Folders have no body to update.");
        }

        var readRevision = AiToolSchema.GetInt(arguments, "revision");

        if (!readRevision.HasValue)
        {
            return AiToolExecution.Failed("A revision is required: the one get_page returned when you read the page.");
        }

        var body = AiToolSchema.GetString(arguments, "body");

        if (body is null)
        {
            return AiToolExecution.Failed("A body is required: the whole new body, as markdown.");
        }

        var bodyTooLarge = PageBody.IsTooLarge(body);

        if (bodyTooLarge)
        {
            return AiToolExecution.Failed(PageBody.TooLargeMessage);
        }

        var result = await Mediator.Send(new GetPageQuery(node.Slug), cancellationToken);
        var page = result.Payload;
        var isFound = result.IsSuccess && page is not null;

        if (!isFound)
        {
            return AiToolExecution.Failed($"Page {pageId} is not in this workspace.");
        }

        var changedSinceRead = page!.Revision != readRevision.Value;

        if (changedSinceRead)
        {
            return AiToolExecution.Failed(
                $"Page {page.Id} changed since you read it (now revision {page.Revision}). Read it again with get_page and propose from that.");
        }

        var requestedTitle = AiToolSchema.GetString(arguments, "title");
        var hasRequestedTitle = !string.IsNullOrWhiteSpace(requestedTitle);
        var title = hasRequestedTitle ? PageTitle.Normalise(requestedTitle) : page.Title;
        var titleTooLong = PageTitle.IsTooLong(title);

        if (titleTooLong)
        {
            return AiToolExecution.Failed(PageTitle.TooLongMessage);
        }

        var taskHandles = AiPageLookup.ReadTaskHandles(body);
        var unknownHandle = taskHandles.FirstOrDefault(handle =>
        {
            return AiPendingReference.Find(ChangeSet, handle, "task") is null;
        });

        if (unknownHandle is not null)
        {
            return AiToolExecution.Failed(AiPendingReference.Missing(unknownHandle, "task"));
        }

        var currentBody = page.Body ?? string.Empty;
        var isRenamed = !string.Equals(title, page.Title, StringComparison.Ordinal);
        var isRewritten = !string.Equals(body, currentBody, StringComparison.Ordinal);

        var changesSomething = isRenamed || isRewritten;

        if (!changesSomething)
        {
            return AiToolExecution.Failed("The proposed body and title match the page as it is.");
        }

        var fields = new List<AiChangeField>();

        if (isRenamed)
        {
            fields.Add(AiChangeFields.Text("name", page.Title, title));
        }

        if (isRewritten)
        {
            fields.Add(AiChangeFields.Text("body", currentBody, body));
        }

        var payload = new Dictionary<string, object>
        {
            ["pageId"] = page.Id,
            ["title"] = title,
            ["body"] = body,
            ["revision"] = readRevision.Value,
        };

        if (taskHandles.Count > 0)
        {
            payload["taskRefs"] = taskHandles;
        }

        var summaryTemplate = isRewritten ? AppText.AiSummaryRewritePage : AppText.AiSummaryRenamePage;

        ChangeSet.Add(new AiChangeDraft
        {
            ToolName = ChangeName,
            EntityType = AiPageLookup.EntityType,
            EntityId = page.Id,
            Summary = Localized.Format(summaryTemplate, page.Title),
            Fields = fields,
            Payload = JsonSerializer.SerializeToDocument(payload),
            ValidationStatus = AiChangeValidationStatus.Valid,
        });

        return AiToolExecution.Success(
            $"Proposed replacing the body of page {page.Id}. "
            + "Nothing has been applied yet — the user must review and apply the change.");
    }
}
