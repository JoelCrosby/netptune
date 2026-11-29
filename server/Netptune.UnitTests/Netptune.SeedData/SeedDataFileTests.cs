using System.Text;

using Amazon.S3;

using FluentAssertions;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Netptune.Core.Enums;
using Netptune.Core.Services;
using Netptune.Core.Storage;
using Netptune.Core.Utilities;
using Netptune.Data.Contexts;
using Netptune.SeedData;
using Netptune.Storage;
using Netptune.Transfer.Enums;

using NSubstitute;

using Xunit;

namespace Netptune.UnitTests.Netptune.SeedData;

public sealed class SeedDataFileTests : IClassFixture<SeedDataWithStorageFixture>
{
    private readonly SeedContext Context;
    private readonly InMemorySeedStorage Storage;

    public SeedDataFileTests(SeedDataWithStorageFixture fixture)
    {
        Context = fixture.Context;
        Storage = fixture.Storage;
    }

    [Fact]
    public void WorkspaceFiles_ShouldBeReadyAndStoredUnderTheHandlersKeyFormats()
    {
        Context.WorkspaceFiles.Should().NotBeEmpty();
        Context.WorkspaceFiles.Select(file => file.ContentId).Should().OnlyHaveUniqueItems();
        Context.WorkspaceFiles.Select(file => file.StorageKey).Should().OnlyHaveUniqueItems();

        foreach (var file in Context.WorkspaceFiles)
        {
            var folder = file.Purpose == WorkspaceFilePurpose.Branding ? "branding" : "files";
            var expectedKey = $"^workspace/{file.WorkspaceId}/{folder}/{file.Id}/[0-9a-f]{{32}}$";
            var stored = Storage.Objects[file.StorageKey];

            file.Status.Should().Be(WorkspaceFileStatus.Ready);
            file.StorageKey.Should().MatchRegex(expectedKey);
            file.SizeBytes.Should().Be(stored.Content.LongLength).And.BePositive();
            file.ContentType.Should().Be(stored.Options.ContentType);
            file.OriginalName.Should().Be(stored.Options.Name);
            stored.Options.Access.Should().Be(StorageAccess.Private);
            file.CreatedByUserId.Should().NotBeNull();
            file.CreatedAt.Should().BeBefore(Context.Now);
        }
    }

    [Fact]
    public void FileRows_ShouldFitTheirColumns()
    {
        using var dbContext = new DataContext();

        var entities = Context.WorkspaceFiles.Cast<object>().Concat(Context.ExportJobs).ToList();

        foreach (var entity in entities)
        {
            var entityType = dbContext.Model.FindEntityType(entity.GetType())!;
            var boundedStrings = entityType.GetProperties()
                .Where(property => property.ClrType == typeof(string) && property.GetMaxLength() is not null)
                .ToList();

            foreach (var property in boundedStrings)
            {
                var value = (string?)property.PropertyInfo!.GetValue(entity);

                (value?.Length ?? 0).Should().BeLessThanOrEqualTo(property.GetMaxLength()!.Value, property.Name);
            }
        }
    }

    [Fact]
    public void TaskFiles_ShouldAttachSeveralFilesToAboutFifteenAcmeTasks()
    {
        var acme = Context.WorkspaceBySlug("acme-corp");
        var filesPerTask = Context.TaskFiles.GroupBy(taskFile => taskFile.ProjectTask).ToList();

        filesPerTask.Should().HaveCountGreaterThanOrEqualTo(15);
        filesPerTask.Should().Contain(group => group.Count() >= 2);
        Context.TaskFiles.Should().OnlyContain(taskFile => taskFile.ProjectTask.Workspace == acme);
        Context.TaskFiles.Should().OnlyContain(taskFile => taskFile.WorkspaceId == taskFile.WorkspaceFile.WorkspaceId);
        Context.TaskFiles.Should().OnlyContain(taskFile => taskFile.WorkspaceFile.Status == WorkspaceFileStatus.Ready);
        Context.TaskFiles.Should().OnlyContain(taskFile => taskFile.WorkspaceFile.Purpose != WorkspaceFilePurpose.Branding);
        Context.TaskFiles.Should().OnlyContain(taskFile => Context.WorkspaceFiles.Contains(taskFile.WorkspaceFile));
    }

    [Fact]
    public void Logos_ShouldReferenceReadyBrandingFilesInTheirOwnWorkspace()
    {
        var logoSlugs = new[] { "acme-corp", "startup-hub" };

        foreach (var workspace in Context.Workspaces)
        {
            var logoFileId = workspace.MetaInfo?.LogoFileId;
            var expectsLogo = logoSlugs.Contains(workspace.Slug);

            if (!expectsLogo)
            {
                logoFileId.Should().BeNull();
                continue;
            }

            var logo = Context.WorkspaceFiles.Single(file => file.ContentId == logoFileId);

            logo.Workspace.Should().BeSameAs(workspace);
            logo.Purpose.Should().Be(WorkspaceFilePurpose.Branding);
            logo.Status.Should().Be(WorkspaceFileStatus.Ready);
            ImageUploadTypes.IsAllowed(logo.ContentType).Should().BeTrue();
        }
    }

    [Fact]
    public void Avatars_ShouldResolveToPublicProfilePictureObjects()
    {
        var options = Options.Create(new S3StorageOptions
        {
            BucketName = InMemorySeedStorage.BucketName,
            Region = "eu-west-2",
            AccessKeyId = "test",
            SecretAccessKey = "test",
            ServiceUrl = InMemorySeedStorage.ServiceUrl,
            ForcePathStyle = true,
        });
        var s3Storage = new S3StorageService(options, NullLogger<S3StorageService>.Instance, Substitute.For<IAmazonS3>());

        Context.Users.Should().HaveCount(7);

        foreach (var user in Context.Users)
        {
            var key = s3Storage.TryResolveProfilePictureKey(user.PictureUrl);
            var stored = Storage.Objects[key!];

            key.Should().MatchRegex($"^user/profile/{user.Id}-[A-Za-z0-9]+\\.png$");
            stored.Options.Access.Should().Be(StorageAccess.PublicRead);
            stored.Options.ContentType.Should().Be("image/png");
        }
    }

    [Fact]
    public void StorageUsedBytes_ShouldMatchWhatTheReconcilerExpects()
    {
        foreach (var workspace in Context.Workspaces)
        {
            var expectedFileUsage = Context.WorkspaceFiles
                .Where(file => file.WorkspaceId == workspace.Id && !file.IsDeleted && !file.QuotaReleased)
                .Where(file => file.Status is WorkspaceFileStatus.Ready or WorkspaceFileStatus.Pending)
                .Sum(file => file.SizeBytes);
            var expectedExportUsage = Context.ExportJobs
                .Where(job => job.WorkspaceId == workspace.Id && !job.IsDeleted && !job.QuotaReleased && job.SizeBytes != null)
                .Sum(job => job.SizeBytes!.Value);

            workspace.StorageUsedBytes.Should().Be(expectedFileUsage + expectedExportUsage);
        }

        Context.WorkspaceBySlug("acme-corp").StorageUsedBytes.Should().BePositive();
    }

    [Fact]
    public void ExportJob_ShouldHaveItsCsvArtefactInTheBucket()
    {
        var job = Context.ExportJobs.Should().ContainSingle().Subject;
        var stored = Storage.Objects[job.StorageKey!];
        var csv = Encoding.UTF8.GetString(stored.Content);
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        job.Workspace!.Slug.Should().Be("acme-corp");
        job.Status.Should().Be(ExportJobStatus.Succeeded);
        job.Format.Should().Be(ExportFormat.Csv);
        job.StorageKey.Should().Be($"{PathConstants.ExportPath("acme-corp")}{job.PublicId:N}/{job.FileName}");
        job.SizeBytes.Should().Be(stored.Content.LongLength);
        job.RowCount.Should().BePositive();
        lines.Should().HaveCount((int)job.RowCount!.Value + 1);
        stored.Options.Access.Should().Be(StorageAccess.Private);
        stored.Options.ContentType.Should().Be(job.ContentType);
        job.ExpiresAt.Should().BeAfter(Context.Now);
    }

    [Fact]
    public void InlineImages_ShouldBeEmbeddedTheWayTheEditorWritesThem()
    {
        var pat21 = Context.TaskBySystemId(Context.WorkspaceBySlug("acme-corp"), "PAT-21");
        var pageBodies = Context.Pages.Select(page => page.Body).OfType<string>().ToList();
        var embeddingTexts = pageBodies.Append(pat21.Description!).ToList();
        var embeddedContentIds = embeddingTexts.SelectMany(InlineMediaReferences.ExtractContentIds).ToList();
        var inlineFiles = Context.WorkspaceFiles.Where(file => file.Purpose == WorkspaceFilePurpose.InlineMedia).ToList();

        embeddedContentIds.Should().BeEquivalentTo(inlineFiles.Select(file => file.ContentId));
        inlineFiles.Should().HaveCount(3).And.OnlyContain(file => file.Status == WorkspaceFileStatus.Ready);

        foreach (var file in inlineFiles)
        {
            var markdown = $"![{file.OriginalName}](/api/workspaces/acme-corp/files/{file.ContentId}/content?disposition=inline)";

            embeddingTexts.Should().Contain(text => text.Contains($"\n\n{markdown}", StringComparison.Ordinal));
        }

        Context.TaskFiles.Should().Contain(taskFile => taskFile.ProjectTask == pat21 && inlineFiles.Contains(taskFile.WorkspaceFile));
    }
}
