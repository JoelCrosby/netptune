using Netptune.Core.Responses;
using Netptune.Core.Services;
using Netptune.Core.Storage;

namespace Netptune.SeedData.Files;

public static class SeedUploads
{
    public static async Task<UploadResponse> Upload(
        IStorageService storage,
        StorageUploadOptions options,
        byte[] content,
        CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content);

        return await Upload(storage, options, stream, cancellationToken);
    }

    public static async Task<UploadResponse> Upload(
        IStorageService storage,
        StorageUploadOptions options,
        Stream content,
        CancellationToken cancellationToken)
    {
        var response = await storage.UploadFileAsync(content, options, cancellationToken);

        if (!response.IsSuccess || response.Payload is null)
        {
            throw new InvalidOperationException($"Seeding could not upload {options.Key} to object storage.");
        }

        return response.Payload;
    }
}
