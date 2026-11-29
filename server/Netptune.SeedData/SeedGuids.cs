using System.Security.Cryptography;
using System.Text;

namespace Netptune.SeedData;

public static class SeedGuids
{
    public static Guid Stable(string identity)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));

        return new Guid(hash.AsSpan(0, 16));
    }
}
