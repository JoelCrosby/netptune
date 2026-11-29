using System.Security.Cryptography;
using System.Text;

using Netptune.Core.Encoding;

namespace Netptune.SeedData;

// The same shape as ToUrlSlug(appendUniqueId: true), with the suffix derived from the identity instead of random,
// so a fresh seed hands out the same sprint and view URLs every time.
public static class SeedSlugs
{
    private const string SuffixAlphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private const int SuffixLength = 12;

    public static string WithStableSuffix(string name, string identity, int? maxLength = null)
    {
        var suffix = $"-{StableSuffix(identity)}";
        var slug = name.ToUrlSlug(maxLength: maxLength - suffix.Length);

        return $"{slug}{suffix}";
    }

    private static string StableSuffix(string identity)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        var characters = hash.Take(SuffixLength).Select(value => SuffixAlphabet[value % SuffixAlphabet.Length]);

        return string.Concat(characters);
    }
}
