using System.Text.Json;

namespace Netptune.Core.Requests;

public sealed class UpdatePreferenceValueRequest
{
    public required string Scope { get; init; }

    public JsonElement Value { get; init; }
}
