using System.Text.Json;

using Netptune.Core.Encoding;
using Netptune.Core.Services;
using Netptune.Core.Storage;
using Netptune.Data.Contexts;
using Netptune.SeedData.Files;
using Netptune.Transfer.Definitions;
using Netptune.Transfer.Entities;
using Netptune.Transfer.Enums;
using Netptune.Transfer.Services;

namespace Netptune.SeedData.Seeders;

// Runs the real exporter over the committed seed, so the artefact is exactly what ExportJobHandler would have
// written for the shared CSV definition. ExportRunner stamps the file name with the time, and the storage key
// keeps the handler's {publicId}/{fileName} shape, so a reseed into a kept bucket leaves the previous CSV behind.
public sealed class ExportJobSeeder : ISeeder
{
    private readonly IStorageService Storage;
    private readonly IExportRunner ExportRunner;

    public ExportJobSeeder(IStorageService storage, IExportRunner exportRunner)
    {
        Storage = storage;
        ExportRunner = exportRunner;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var acme = context.WorkspaceBySlug("acme-corp");
        var requester = context.Users[0];
        var exportDefinition = context.ExportDefinitions.First(definition => definition.Format == ExportFormat.Csv);
        var publicId = SeedGuids.Stable($"{acme.Slug}/export/{exportDefinition.Name}");
        var isAlreadySeeded = context.ExportJobs.Any(job => job.PublicId == publicId);

        if (isAlreadySeeded)
        {
            return;
        }

        var definition = exportDefinition.Definition.Deserialize<ExportDefinitionModel>(JsonOptions.Default)!;
        var runRequest = new ExportRunRequest
        {
            WorkspaceId = acme.Id,
            WorkspaceSlug = acme.Slug,
            Definition = definition,
        };

        var result = await ExportRunner.Run(runRequest, (_, _) => Task.CompletedTask, ct);

        await using var content = result.Content;

        var sizeBytes = content.Length;
        var storageKey = $"{PathConstants.ExportPath(acme.Slug)}{publicId:N}/{result.FileName}";
        var uploadOptions = new StorageUploadOptions
        {
            Name = result.FileName,
            Key = storageKey,
            ContentType = result.ContentType,
            Access = StorageAccess.Private,
        };

        await SeedUploads.Upload(Storage, uploadOptions, content, ct);

        var completedAt = context.Now.AddHours(-3);
        var startedAt = completedAt.AddSeconds(-4);
        var job = new ExportJob
        {
            PublicId = publicId,
            Status = ExportJobStatus.Succeeded,
            RecordType = definition.RecordType,
            Format = definition.Format,
            Definition = JsonSerializer.SerializeToDocument(definition, JsonOptions.Default),
            RequestedBy = requester.Id,
            Name = exportDefinition.Name,
            RowCount = result.RowCount,
            SizeBytes = sizeBytes,
            StorageKey = storageKey,
            FileName = result.FileName,
            ContentType = result.ContentType,
            ProgressPercent = 100,
            ProgressMessage = "Complete",
            StartedAt = startedAt,
            CompletedAt = completedAt,
            CreatedAt = startedAt.AddSeconds(-1),
            ExpiresAt = startedAt.AddDays(ExportJob.DefaultRetentionDays),
            Workspace = acme,
            CreatedByUserId = requester.Id,
            OwnerId = requester.Id,
        };

        acme.StorageUsedBytes += sizeBytes;
        context.ExportJobs.Add(job);

        await dbContext.ExportJobs.AddAsync(job, ct);
    }
}
