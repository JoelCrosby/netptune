using System.Security.Cryptography;
using System.Text;

using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Storage;

namespace Netptune.SeedData.Files;

// The handlers put a random GUID in each key. Seeded keys derive it from what the file is instead, so seeding
// again into a bucket that survived a database reset overwrites the earlier objects rather than orphaning them.
public static class SeedFileKeys
{
    public static string Segment(string identity)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));

        return Convert.ToHexStringLower(hash.AsSpan(0, 16));
    }

    public static string ContentId(string identity) => Segment($"content:{identity}")[..12];

    public static string StorageKey(WorkspaceFile file, string identity)
    {
        var segment = Segment(identity);

        if (file.Purpose == WorkspaceFilePurpose.Branding)
        {
            return $"{PathConstants.BrandingPath(file.WorkspaceId)}{file.Id}/{segment}";
        }

        return $"workspace/{file.WorkspaceId}/files/{file.Id}/{segment}";
    }

    public static string InlineImageMarkdown(WorkspaceFile file)
    {
        var contentUrl = BrandingContent.Url(file.Workspace!.Slug, file.ContentId);

        return $"![{file.OriginalName}]({contentUrl})";
    }
}
