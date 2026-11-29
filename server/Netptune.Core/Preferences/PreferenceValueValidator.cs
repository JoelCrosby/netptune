using System.Text.Json;

namespace Netptune.Core.Preferences;

public static class PreferenceValueValidator
{
    public static bool IsValid(
        PreferenceDefinition definition,
        string scope,
        JsonElement value,
        int? workspaceId)
    {
        var isAllowedScope = definition.AllowedScopes.Contains(scope);
        var lacksWorkspace = scope == PreferenceScopes.Workspace && workspaceId is null;

        if (!isAllowedScope || lacksWorkspace)
        {
            return false;
        }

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

            if (value.ValueKind != JsonValueKind.String)
            {
                return false;
            }
        }

        if (definition.Options.Count == 0)
        {
            return true;
        }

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
