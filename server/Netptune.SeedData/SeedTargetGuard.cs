using System.Net;

using Npgsql;

namespace Netptune.SeedData;

// Seeding writes a fixed API key with write scopes, a known invite code and a known password, so it must never
// reach a database other people can sign in to.
public static class SeedTargetGuard
{
    public static void EnsureLocal(string? connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var hostList = builder.Host ?? string.Empty;
        var hosts = hostList.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var isLocal = hosts.Length > 0 && hosts.All(IsLocalHost);

        if (!isLocal)
        {
            throw new InvalidOperationException(
                $"Refusing to seed database host '{builder.Host}': seed data carries known credentials and is only " +
                "written to a Postgres server on localhost, 127.0.0.1, ::1 or a local socket.");
        }
    }

    // The seeder opens the bucket to public reads and writes known objects into it, so it only ever talks to an
    // object store on this machine.
    public static void EnsureLocalStorage(string? serviceUrl)
    {
        var isAbsolute = Uri.TryCreate(serviceUrl, UriKind.Absolute, out var uri);
        var isLocal = isAbsolute && IsLoopbackHost(uri!.IdnHost);

        if (!isLocal)
        {
            throw new InvalidOperationException(
                $"Refusing to seed object storage at '{serviceUrl}': Storage:S3:ServiceUrl must point at " +
                "localhost, 127.0.0.1 or ::1.");
        }
    }

    private static bool IsLocalHost(string host)
    {
        var hostName = host.Split(':')[0];
        var isUnixSocket = host.StartsWith('/');
        var isLoopbackHost = IsLoopbackHost(host) || IsLoopbackHost(hostName);

        return isUnixSocket || isLoopbackHost;
    }

    private static bool IsLoopbackHost(string host)
    {
        var isLocalhostName = string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase);

        return isLocalhostName || IsLoopbackAddress(host);
    }

    private static bool IsLoopbackAddress(string value)
    {
        var isAddress = IPAddress.TryParse(value, out var address);

        return isAddress && IPAddress.IsLoopback(address!);
    }
}
