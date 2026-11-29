using Netptune.Core.Responses;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Storage;

namespace Netptune.UnitTests.Netptune.SeedData;

// Path-style like the local RustFS server, so avatar URLs carry the bucket name the way they do in a real seed.
public sealed class InMemorySeedStorage : IStorageService
{
    public const string ServiceUrl = "http://localhost:9400";

    public const string BucketName = "netptune-local";

    public Dictionary<string, StoredObject> Objects { get; } = [];

    public async Task<ClientResponse<UploadResponse>> UploadFileAsync(Stream stream, StorageUploadOptions uploadOptions, CancellationToken cancellationToken = default)
    {
        using var memory = new MemoryStream();

        await stream.CopyToAsync(memory, cancellationToken);

        var content = memory.ToArray();

        Objects[uploadOptions.Key] = new StoredObject(uploadOptions, content);

        var upload = new UploadResponse
        {
            Name = uploadOptions.Name,
            Key = uploadOptions.Key,
            Path = uploadOptions.Key,
            Uri = $"{ServiceUrl}/{BucketName}/{uploadOptions.Key}",
            Size = content.LongLength,
        };

        return ClientResponse<UploadResponse>.Success(upload);
    }

    public Task<Uri?> GetReadUriAsync(StorageReadOptions readOptions, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task DeleteFileAsync(string key, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task DeleteFilesAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException();
    }

    public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Objects.ContainsKey(key));
    }

    public string? TryResolveProfilePictureKey(string? pictureUrl)
    {
        throw new NotSupportedException();
    }
}
