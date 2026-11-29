using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Services;
using Netptune.Core.Storage;
using Netptune.Data.Contexts;
using Netptune.SeedData.Files;

namespace Netptune.SeedData.Seeders;

public sealed class WorkspaceFileUploadSeeder : ISeeder
{
    private readonly IStorageService Storage;

    public WorkspaceFileUploadSeeder(IStorageService storage)
    {
        Storage = storage;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var now = context.Now;

        foreach (var file in context.WorkspaceFiles)
        {
            var source = context.FileSources[file];
            var storageKey = SeedFileKeys.StorageKey(file, source.Identity);
            var content = SeedAssets.Read(source.Asset);
            var uploadOptions = new StorageUploadOptions
            {
                Name = file.OriginalName,
                Key = storageKey,
                ContentType = file.ContentType,
                Access = StorageAccess.Private,
            };

            await SeedUploads.Upload(Storage, uploadOptions, content, ct);

            file.StorageKey = storageKey;
            file.Status = WorkspaceFileStatus.Ready;
            file.CreatedAt = UploadedAt(context, file, now);
        }
    }

    // EventRecordSeeder has backdated the tasks by now, so an attachment lands a few hours after its
    // task was created.
    private static DateTime UploadedAt(SeedContext context, WorkspaceFile file, DateTime now)
    {
        var fileIndex = context.WorkspaceFiles.IndexOf(file);
        var linkedTask = context.TaskFiles.FirstOrDefault(taskFile => taskFile.WorkspaceFile == file)?.ProjectTask;

        if (linkedTask is null)
        {
            return now.AddDays(-30).AddHours(fileIndex);
        }

        var afterTaskCreated = linkedTask.CreatedAt.AddHours(2 + fileIndex % 6);

        return afterTaskCreated < now ? afterTaskCreated : now.AddMinutes(-fileIndex);
    }
}
