namespace Netptune.Core.Storage;

public static class StorageKeys
{
    public static string? TryResolveProfilePictureKey(string? pictureUrl, string? keyPathPrefix = null)
    {
        if (string.IsNullOrWhiteSpace(pictureUrl))
        {
            return null;
        }

        if (!Uri.TryCreate(pictureUrl, UriKind.Absolute, out var uri))
        {
            return null;
        }

        // A profile picture URL can also be an external provider avatar,
        // which has no storage key and must never be treated as one.

        var path = uri.AbsolutePath.TrimStart('/');
        var key = StripKeyPathPrefix(path, keyPathPrefix);
        var isProfilePicture = key.StartsWith(PathConstants.ProfilePicturePath, StringComparison.Ordinal);

        return isProfilePicture ? key : null;
    }

    private static string StripKeyPathPrefix(string path, string? keyPathPrefix)
    {
        if (string.IsNullOrEmpty(keyPathPrefix))
        {
            return path;
        }

        var prefix = $"{keyPathPrefix}/";
        var hasPrefix = path.StartsWith(prefix, StringComparison.Ordinal);

        return hasPrefix ? path[prefix.Length..] : path;
    }
}
