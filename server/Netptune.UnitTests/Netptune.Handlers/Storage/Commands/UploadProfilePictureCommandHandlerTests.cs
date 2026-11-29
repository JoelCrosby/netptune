using FluentAssertions;

using Microsoft.Extensions.Logging.Abstractions;

using Netptune.Core.Responses;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Storage;
using Netptune.Core.UnitOfWork;
using Netptune.Handlers.Storage.Commands;

using NSubstitute;
using NSubstitute.ReturnsExtensions;

using Xunit;

namespace Netptune.UnitTests.Netptune.Handlers.Storage.Commands;

public class UploadProfilePictureCommandHandlerTests
{
    private const string PreviousUrl = "http://localhost:9000/s3/bucket/user/profile/old.png";

    private readonly UploadProfilePictureCommandHandler Handler;
    private readonly INetptuneUnitOfWork UnitOfWork = Substitute.For<INetptuneUnitOfWork>();
    private readonly IIdentityService Identity = Substitute.For<IIdentityService>();
    private readonly IStorageService Storage = Substitute.For<IStorageService>();

    public UploadProfilePictureCommandHandlerTests()
    {
        var user = AutoFixtures.AppUser;

        user.PictureUrl = PreviousUrl;

        Identity.GetCurrentUserId().Returns(user.Id);
        UnitOfWork.Users.GetAsync(user.Id, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(user);

        var upload = new UploadResponse
        {
            Name = "new.png",
            Key = "user/profile/new.png",
            Path = "user/profile/new.png",
            Uri = "http://localhost:9000/s3/bucket/user/profile/new.png",
            Size = 3,
        };

        Storage
            .UploadFileAsync(Arg.Any<Stream>(), Arg.Any<StorageUploadOptions>(), Arg.Any<CancellationToken>())
            .Returns(ClientResponse<UploadResponse>.Success(upload));

        Handler = new(UnitOfWork, Identity, Storage, NullLogger<UploadProfilePictureCommandHandler>.Instance);
    }

    [Fact]
    public async Task Handle_ShouldDeleteThePreviousPicture_ByTheKeyTheStorageServiceResolves()
    {
        Storage.TryResolveProfilePictureKey(PreviousUrl).Returns("user/profile/old.png");

        await Upload();

        await Storage.Received(1).DeleteFileAsync("user/profile/old.png", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ShouldKeepThePreviousPicture_WhenTheStorageServiceResolvesNoKey()
    {
        Storage.TryResolveProfilePictureKey(PreviousUrl).ReturnsNull();

        await Upload();

        await Storage.DidNotReceive().DeleteFileAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private async Task Upload()
    {
        using var content = new MemoryStream([1, 2, 3]);
        var command = new UploadProfilePictureCommand
        {
            Content = content,
            FileName = "new.png",
            ContentType = "image/png",
            Length = content.Length,
        };

        var result = await Handler.Handle(command, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue();
    }
}
