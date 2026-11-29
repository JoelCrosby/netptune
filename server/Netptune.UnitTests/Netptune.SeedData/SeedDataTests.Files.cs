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

public sealed partial class SeedDataTests
{
    [Fact]
    public void Files_ShouldBeSkippedWithoutObjectStorage()
    {
        Context.WorkspaceFiles.Should().BeEmpty();
        Context.TaskFiles.Should().BeEmpty();
        Context.ExportJobs.Should().BeEmpty();
        Context.InlineImages.Should().BeEmpty();
        Context.Workspaces.Should().OnlyContain(workspace => workspace.StorageUsedBytes == 0 && workspace.MetaInfo!.LogoFileId == null);
        Context.Users.Should().OnlyContain(user => user.PictureUrl!.StartsWith("https://i.pravatar.cc/", StringComparison.Ordinal));
    }

    [Fact]
    public void Files_ShouldLeaveNoImagesInContentWithoutObjectStorage()
    {
        var bodies = Context.Pages.Select(page => page.Body).OfType<string>().ToList();
        var descriptions = Context.Tasks.Select(task => task.Description).OfType<string>().ToList();

        bodies.Concat(descriptions).Should().OnlyContain(text => !text.Contains("](/api/workspaces/", StringComparison.Ordinal));
        Context.Pages.Should().NotBeEmpty();
        Context.ExportDefinitions.Should().NotBeEmpty();
    }
}
