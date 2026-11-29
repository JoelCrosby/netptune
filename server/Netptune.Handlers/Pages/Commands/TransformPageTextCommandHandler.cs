using System.Text.RegularExpressions;

using Mediator;

using Netptune.Core.Entities;
using Netptune.Core.Localization;
using Netptune.Core.Models.Ai;
using Netptune.Core.Models.Pages;
using Netptune.Core.Requests.Pages;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Services.Ai;
using Netptune.Core.UnitOfWork;

namespace Netptune.Handlers.Pages.Commands;

public sealed record TransformPageTextCommand(TransformPageTextRequest Request) : IRequest<ClientResponse<TransformPageTextResult>>;

public sealed partial class TransformPageTextCommandHandler
    : IRequestHandler<TransformPageTextCommand, ClientResponse<TransformPageTextResult>>
{
    public const int MaxTextLength = 20_000;
    public const int MaxLanguageLength = 40;

    private static readonly Dictionary<string, AiPageTransformAction> Actions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["summarise"] = AiPageTransformAction.Summarise,
        ["tighten"] = AiPageTransformAction.Tighten,
        ["translate"] = AiPageTransformAction.Translate,
        ["continue"] = AiPageTransformAction.Continue,
    };

    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IIdentityService Identity;
    private readonly IAiPageTransformer Transformer;
    private readonly IAiCredentialProtector Protector;
    private readonly IAiSpendService Spend;
    private readonly IAiCredentialResolver Credentials;
    private readonly IAiUsageRecorder AiUsageRecorder;

    public TransformPageTextCommandHandler(
        INetptuneUnitOfWork unitOfWork,
        IIdentityService identity,
        IAiPageTransformer transformer,
        IAiCredentialProtector protector,
        IAiSpendService spend,
        IAiCredentialResolver credentials,
        IAiUsageRecorder aiUsageRecorder)
    {
        UnitOfWork = unitOfWork;
        Identity = identity;
        Transformer = transformer;
        Protector = protector;
        Spend = spend;
        Credentials = credentials;
        AiUsageRecorder = aiUsageRecorder;
    }

    public async ValueTask<ClientResponse<TransformPageTextResult>> Handle(
        TransformPageTextCommand request,
        CancellationToken cancellationToken)
    {
        var input = request.Request;
        var isKnownAction = Actions.TryGetValue(input.Action ?? string.Empty, out var action);

        if (!isKnownAction)
        {
            return ClientResponse<TransformPageTextResult>.Failed(AppText.ErrorUnknownAction);
        }

        var text = input.Text?.Trim() ?? string.Empty;

        if (text.Length == 0)
        {
            return ClientResponse<TransformPageTextResult>.Failed(AppText.ErrorNoTextWork);
        }

        if (text.Length > MaxTextLength)
        {
            return ClientResponse<TransformPageTextResult>.Failed(AppText.ErrorPassageTooLongForAssistant);
        }

        var language = input.Language?.Trim();
        var needsLanguage = action == AiPageTransformAction.Translate;
        var isLanguageName = IsLanguageName(language);
        var lacksLanguage = needsLanguage && !isLanguageName;

        if (lacksLanguage)
        {
            return ClientResponse<TransformPageTextResult>.Failed(AppText.ErrorChooseLanguageTranslate);
        }

        var workspaceId = await Identity.GetWorkspaceId();
        var page = await UnitOfWork.Pages.GetLiveInWorkspace(input.PageId, workspaceId, true, cancellationToken);

        if (page is null)
        {
            return ClientResponse<TransformPageTextResult>.NotFound;
        }

        var workspace = await UnitOfWork.Workspaces.GetAsync(workspaceId, true, cancellationToken);

        var assistantEnabled = workspace?.AssistantEnabled == true;

        if (!assistantEnabled)
        {
            return ClientResponse<TransformPageTextResult>.Failed(AppText.ErrorAssistantTurnedOffWorkspace);
        }

        var spend = await Spend.GetStatus(workspace!, cancellationToken);

        if (spend.IsOverCap)
        {
            return ClientResponse<TransformPageTextResult>.Failed(AppText.AiSpendCapReached);
        }

        var userId = Identity.GetCurrentUserId();
        var credentials = await Credentials.Resolve(userId, workspaceId, cancellationToken);
        var credential = credentials.FirstOrDefault();

        if (credential is null)
        {
            return ClientResponse<TransformPageTextResult>.Failed(AppText.ErrorNoAssistantKeySetUpWorkspace);
        }

        var transformRequest = new AiPageTransformRequest
        {
            Provider = credential.Provider,
            ApiKey = Protector.Unprotect(credential.Secret),
            Action = action,
            Text = text,
            Language = needsLanguage ? language : null,
            PageTitle = page.Title,
        };
        var result = await Transformer.Transform(transformRequest, cancellationToken);
        var origin = new AiUsageOrigin(workspaceId, userId, AiUsagePurposes.PageTransform);

        // Booked whatever came back: the tokens were spent either way.
        await AiUsageRecorder.Record(origin, credential, result.Model, result.Usage, cancellationToken);
        await Credentials.MarkUsed(credential, cancellationToken);
        await UnitOfWork.CompleteAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(result.Text))
        {
            return ClientResponse<TransformPageTextResult>.Failed(AppText.ErrorAssistantReturnedNothingTryAgain);
        }

        return ClientResponse<TransformPageTextResult>.Success(new TransformPageTextResult { Text = result.Text });
    }

    private static bool IsLanguageName(string? language)
    {
        var hasLanguage = !string.IsNullOrWhiteSpace(language);
        var isShort = language?.Length <= MaxLanguageLength;

        return hasLanguage && isShort && LanguageNamePattern().IsMatch(language!);
    }

    [GeneratedRegex(@"^[\p{L}][\p{L} \-]*$")]
    private static partial Regex LanguageNamePattern();
}
