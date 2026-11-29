using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Meta;
using Netptune.Data.Contexts;
using Netptune.SeedData.Files;

namespace Netptune.SeedData.Seeders;

// Adds the rows Pending, as the upload handlers do, because a storage key carries the file's id. They only
// become Ready in WorkspaceFileUploadSeeder once their object is in the bucket, and nothing commits before then.
public sealed class WorkspaceFileSeeder : ISeeder
{
    private const string AcmeSlug = "acme-corp";

    private sealed record TaskAttachments(string SystemId, SeedAssetFile[] Files);

    private sealed record InlineImage(string Key, SeedAssetFile Asset, string? TaskSystemId);

    private sealed record FileSeed
    {
        public required Workspace Workspace { get; init; }

        public required WorkspaceFilePurpose Purpose { get; init; }

        public required SeedAssetFile Asset { get; init; }

        public required string Identity { get; init; }

        public required AppUser Uploader { get; init; }
    }

    private static readonly TaskAttachments[] Attachments =
    [
        new("PAT-2", [SeedAssets.IdempotencySpec, SeedAssets.GatewayLog]),
        new("PAT-5", [SeedAssets.LatencyDashboard]),
        new("PAT-8", [SeedAssets.IdempotencySpec]),
        new("PAT-9", [SeedAssets.LoadTestResults, SeedAssets.LatencyDashboard]),
        new("PAT-10", [SeedAssets.GatewayLog]),
        new("PAT-21", [SeedAssets.GatewayLog]),
        new("PAT-22", [SeedAssets.LoadTestResults]),
        new("PAT-27", [SeedAssets.GatewayLog, SeedAssets.LatencyDashboard]),
        new("PAT-28", [SeedAssets.CheckoutError]),
        new("MOB-1", [SeedAssets.GatewayLog]),
        new("MOB-5", [SeedAssets.CheckoutError]),
        new("MOB-14", [SeedAssets.CheckoutError, SeedAssets.BoardOverview]),
        new("MOB-17", [SeedAssets.BoardOverview]),
        new("MOB-21", [SeedAssets.BoardOverview]),
        new("MOB-25", [SeedAssets.BoardOverview, SeedAssets.GatewayLog, SeedAssets.LoadTestResults]),
        new("MOB-32", [SeedAssets.CheckoutError]),
    ];

    private static readonly InlineImage[] InlineImages =
    [
        new("pat-21-latency", SeedAssets.LatencyDashboard, "PAT-21"),
        new("incident-latency", SeedAssets.LatencyDashboard, null),
        new("error-catalogue-checkout", SeedAssets.CheckoutError, null),
    ];

    private static readonly string[] LogoWorkspaceSlugs = [AcmeSlug, "startup-hub"];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var acme = context.WorkspaceBySlug(AcmeSlug);

        AddTaskAttachments(context, acme);
        AddInlineImages(context, acme);
        AddLogos(context);

        await dbContext.WorkspaceFiles.AddRangeAsync(context.WorkspaceFiles, ct);
        await dbContext.TaskFiles.AddRangeAsync(context.TaskFiles, ct);
    }

    private static void AddTaskAttachments(SeedContext context, Workspace acme)
    {
        foreach (var attachments in Attachments)
        {
            var task = context.TaskBySystemId(acme, attachments.SystemId);

            foreach (var asset in attachments.Files)
            {
                var file = AddFile(context, new FileSeed
                {
                    Workspace = acme,
                    Purpose = WorkspaceFilePurpose.TaskFile,
                    Asset = asset,
                    Identity = $"{acme.Slug}/task/{attachments.SystemId}/{asset.FileName}",
                    Uploader = task.Owner!,
                });

                LinkToTask(context, file, task);
            }
        }
    }

    private static void AddInlineImages(SeedContext context, Workspace acme)
    {
        var contributors = context.ContributorsFor(acme);

        foreach (var (image, index) in InlineImages.Select((image, index) => (image, index)))
        {
            var task = image.TaskSystemId is null ? null : context.TaskBySystemId(acme, image.TaskSystemId);
            var uploader = task?.Owner ?? contributors[index % contributors.Count];
            var file = AddFile(context, new FileSeed
            {
                Workspace = acme,
                Purpose = WorkspaceFilePurpose.InlineMedia,
                Asset = image.Asset,
                Identity = $"{acme.Slug}/inline/{image.Key}/{image.Asset.FileName}",
                Uploader = uploader,
            });

            context.InlineImages[image.Key] = file;

            if (task is null)
            {
                continue;
            }

            var imageMarkdown = SeedFileKeys.InlineImageMarkdown(file);

            task.Description = $"{task.Description}\n\n{imageMarkdown}";
            LinkToTask(context, file, task);
        }
    }

    private static void AddLogos(SeedContext context)
    {
        foreach (var slug in LogoWorkspaceSlugs)
        {
            var workspace = context.WorkspaceBySlug(slug);
            var asset = SeedAssets.Logo(slug);
            var file = AddFile(context, new FileSeed
            {
                Workspace = workspace,
                Purpose = WorkspaceFilePurpose.Branding,
                Asset = asset,
                Identity = $"{slug}/branding/logo/{asset.FileName}",
                Uploader = workspace.Owner!,
            });

            workspace.MetaInfo ??= new WorkspaceMeta();
            workspace.MetaInfo.LogoFileId = file.ContentId;
        }
    }

    private static WorkspaceFile AddFile(SeedContext context, FileSeed seed)
    {
        var sizeBytes = SeedAssets.Read(seed.Asset).LongLength;
        var file = new WorkspaceFile
        {
            ContentId = SeedFileKeys.ContentId(seed.Identity),
            Purpose = seed.Purpose,
            Status = WorkspaceFileStatus.Pending,
            OriginalName = seed.Asset.FileName,
            StorageKey = $"pending/{SeedFileKeys.Segment(seed.Identity)}",
            ContentType = seed.Asset.ContentType,
            SizeBytes = sizeBytes,
            Workspace = seed.Workspace,
            CreatedByUserId = seed.Uploader.Id,
            OwnerId = seed.Uploader.Id,
        };

        seed.Workspace.StorageUsedBytes += sizeBytes;
        context.WorkspaceFiles.Add(file);
        context.FileSources[file] = new SeedFileSource(seed.Asset, seed.Identity);

        return file;
    }

    private static void LinkToTask(SeedContext context, WorkspaceFile file, ProjectTask task)
    {
        context.TaskFiles.Add(new TaskFile
        {
            Workspace = task.Workspace!,
            ProjectTask = task,
            WorkspaceFile = file,
        });
    }
}
