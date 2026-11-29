using HashidsNet;

using Netptune.Core.Services;
using Netptune.Core.Storage;
using Netptune.Data.Contexts;
using Netptune.SeedData.Files;

namespace Netptune.SeedData.Seeders;

public sealed class ProfilePictureSeeder : ISeeder
{
    private const int StableHashidSeed = 1;

    private readonly IStorageService Storage;

    public ProfilePictureSeeder(IStorageService storage)
    {
        Storage = storage;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        foreach (var user in context.Users)
        {
            var asset = SeedAssets.Avatar(user.Firstname);
            var content = SeedAssets.Read(asset);
            var extension = ImageUploadTypes.ExtensionFor(asset.ContentType);
            var hashid = new Hashids(user.Id).Encode(StableHashidSeed);
            var key = Path.Join(PathConstants.ProfilePicturePath, $"{user.Id}-{hashid}{extension}");
            var uploadOptions = new StorageUploadOptions
            {
                Name = key,
                Key = key,
                ContentType = asset.ContentType,
                Access = StorageAccess.PublicRead,
            };

            var upload = await SeedUploads.Upload(Storage, uploadOptions, content, ct);

            user.PictureUrl = upload.Uri;
        }
    }
}
