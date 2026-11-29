using System.Text.Json;

using Mediator;

using Netptune.Core.Entities;
using Netptune.Core.Localization;
using Netptune.Core.Preferences;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.UnitOfWork;
using Netptune.Services.Preferences;

namespace Netptune.Handlers.UserPreferences.Commands;

public sealed record SetUserPreferenceValueCommand : IRequest<ClientResponse<ResolvedPreferenceValue>>
{
    public required string Key { get; init; }

    public required string Scope { get; init; }

    public required JsonElement Value { get; init; }
}

public sealed class SetUserPreferenceValueCommandHandler
    : IRequestHandler<SetUserPreferenceValueCommand, ClientResponse<ResolvedPreferenceValue>>
{
    private readonly IIdentityService Identity;
    private readonly INetptuneUnitOfWork UnitOfWork;
    private readonly IPreferenceDefinitionRegistry Registry;
    private readonly PreferenceValueResolver Resolver;

    public SetUserPreferenceValueCommandHandler(
        IIdentityService identity,
        INetptuneUnitOfWork unitOfWork,
        IPreferenceDefinitionRegistry registry,
        PreferenceValueResolver resolver)
    {
        Identity = identity;
        UnitOfWork = unitOfWork;
        Registry = registry;
        Resolver = resolver;
    }

    public async ValueTask<ClientResponse<ResolvedPreferenceValue>> Handle(
        SetUserPreferenceValueCommand request,
        CancellationToken cancellationToken)
    {
        var userId = Identity.GetCurrentUserId();
        var workspaceId = await Resolver.TryGetWorkspaceId();

        var definition = Registry.Find(request.Key);
        if (definition is null || !Validate(definition, request.Scope, request.Value, workspaceId))
        {
            return ClientResponse<ResolvedPreferenceValue>.Failed(AppText.ErrorInvalidPreferenceKeyScopeValue);
        }

        var scopedWorkspaceId = request.Scope == PreferenceScopes.Workspace ? workspaceId : null;
        var entity = await UnitOfWork.UserPreferences.GetScopedValue(
            userId,
            request.Key,
            scopedWorkspaceId,
            cancellationToken);

        var now = DateTime.UtcNow;

        if (entity is null)
        {
            await UnitOfWork.UserPreferences.AddAsync(new UserPreferenceValue
            {
                UserId = userId,
                WorkspaceId = scopedWorkspaceId,
                Key = request.Key,
                Value = JsonSerializer.SerializeToDocument(request.Value),
                CreatedAt = now,
                UpdatedAt = now,
            }, cancellationToken);
        }
        else
        {
            entity.Value = JsonSerializer.SerializeToDocument(request.Value);
            entity.UpdatedAt = now;
        }

        await UnitOfWork.CompleteAsync(cancellationToken);

        var result = await Resolver.Resolve(userId, workspaceId, definition, cancellationToken);

        return ClientResponse<ResolvedPreferenceValue>.Success(result);
    }

    private static bool Validate(
        PreferenceDefinition definition,
        string scope,
        JsonElement value,
        int? workspaceId)
    {
        if (!definition.AllowedScopes.Contains(scope)) return false;
        if (scope == PreferenceScopes.Workspace && workspaceId is null) return false;

        if (definition.ValueType == "number-array")
        {
            return IsNumberArray(value);
        }

        if (definition.ValueType == "number-array-map")
        {
            return value.ValueKind == JsonValueKind.Object
                   && value.EnumerateObject().All(property => IsNumberArray(property.Value));
        }

        if (definition.ValueType == "string-map")
        {
            return value.ValueKind == JsonValueKind.Object
                   && value.EnumerateObject().All(property => property.Value.ValueKind == JsonValueKind.String);
        }

        if (definition.ValueType == "boolean")
        {
            return value.ValueKind is JsonValueKind.True or JsonValueKind.False;
        }

        if (definition.ValueType == "number")
        {
            if (value.ValueKind == JsonValueKind.Null)
            {
                return definition.DefaultValue.ValueKind == JsonValueKind.Null;
            }

            return value.ValueKind == JsonValueKind.Number;
        }

        if (definition.ValueType == "string")
        {
            if (value.ValueKind == JsonValueKind.Null)
            {
                return definition.DefaultValue.ValueKind == JsonValueKind.Null;
            }

            if (value.ValueKind != JsonValueKind.String) return false;
        }

        if (definition.Options.Count == 0) return true;

        var stringValue = value.GetString();

        return definition.Options.Any(option =>
            string.Equals(option.Value, stringValue, StringComparison.Ordinal));
    }

    private static bool IsNumberArray(JsonElement value)
    {
        return value.ValueKind == JsonValueKind.Array
               && value.EnumerateArray().All(element => element.ValueKind == JsonValueKind.Number);
    }
}
