using AutoFixture;

using FluentAssertions;

using Microsoft.Extensions.Options;

using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Models.Options;
using Netptune.Core.Requests;
using Netptune.Core.Responses.Common;
using Netptune.Core.Services;
using Netptune.Core.Services.Activity;
using Netptune.Core.UnitOfWork;
using Netptune.Core.ViewModels.Workspace;
using Netptune.Handlers.Workspaces.Commands;
using Netptune.Services.Onboarding;
using Netptune.Services.Workspaces;

using NSubstitute;

using Xunit;

namespace Netptune.UnitTests.Netptune.Handlers.Workspaces.Commands;

public class CreateWorkspaceCommandHandlerTests
{
    private readonly Fixture Fixture = new();
    private readonly CreateWorkspaceCommandHandler Handler;
    private readonly INetptuneUnitOfWork UnitOfWork = Substitute.For<INetptuneUnitOfWork>();
    private readonly IIdentityService Identity = Substitute.For<IIdentityService>();
    private readonly IActivityLogger Activity = Substitute.For<IActivityLogger>();

    public CreateWorkspaceCommandHandlerTests()
    {
        var templateApplicator = new WorkspaceSetupTemplateApplicator(UnitOfWork);
        var storageOptions = Options.Create(new WorkspaceStorageOptions());
        var workspaceFactory = new WorkspaceFactory(UnitOfWork, templateApplicator, storageOptions);

        Handler = new(Identity, Activity, workspaceFactory);
        ConfigureTemplateRepositories();
    }

    private void ConfigureTemplateRepositories()
    {
        UnitOfWork.Statuses
            .GetAllInWorkspace(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);
        UnitOfWork.RelationTypes
            .GetAllInWorkspace(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);
        UnitOfWork.Tags
            .GetTagsInWorkspace(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);
    }

    [Fact]
    public async Task Create_ShouldReturnCorrectly_WhenInputValid()
    {
        var request = Fixture.Build<AddWorkspaceRequest>()
            .Without(item => item.TemplateKey)
            .Create();

        Identity.GetWorkspaceKey().Returns("key");
        Identity.GetCurrentUser().Returns(AutoFixtures.AppUser);
        UnitOfWork.InvokeTransaction<ClientResponse<WorkspaceViewModel>>();
        UnitOfWork.Statuses
            .GetTaskStatusByKey(Arg.Any<int>(), "new", TestContext.Current.CancellationToken)
            .Returns(AutoFixtures.TaskStatus with { Id = 5 });
        UnitOfWork.Workspaces.AddAsync(Arg.Any<Workspace>(), TestContext.Current.CancellationToken).Returns(x => x.Arg<Workspace>());
        UnitOfWork.Projects.GenerateProjectKey(Arg.Any<string>(), Arg.Any<int>(), TestContext.Current.CancellationToken).Returns("key");

        var result = await Handler.Handle(new CreateWorkspaceCommand(request), TestContext.Current.CancellationToken);

        result.Should().NotBeNull();
        result.Payload.Should().NotBeNull();
        result.IsSuccess.Should().BeTrue();
        result.Payload!.Name.Should().Be(request.Name);
        result.Payload.Description.Should().Be(request.Description);
        result.Payload.Slug.Should().NotBeNull();
        await UnitOfWork.Workspaces.Received(1).AddAsync(
            Arg.Is<Workspace>(workspace => workspace.WorkspaceUsers.Count == 1
                && workspace.WorkspaceUsers.Single().Role == WorkspaceRole.Owner
                && workspace.WorkspaceUsers.Single().Permissions.ToHashSet()
                    .SetEquals(NetptunePermissions.All)),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Create_CallCompleteAsync_WhenInputValid()
    {
        var request = Fixture.Build<AddWorkspaceRequest>()
            .Without(item => item.TemplateKey)
            .Create();

        Identity.GetWorkspaceKey().Returns("key");
        Identity.GetCurrentUser().Returns(AutoFixtures.AppUser);
        UnitOfWork.InvokeTransaction<ClientResponse<WorkspaceViewModel>>();
        UnitOfWork.Statuses.GetTaskStatusByKey(Arg.Any<int>(), "new", TestContext.Current.CancellationToken)
            .Returns(AutoFixtures.TaskStatus with { Id = 5 });
        UnitOfWork.Workspaces.AddAsync(Arg.Any<Workspace>(), TestContext.Current.CancellationToken).Returns(x => x.Arg<Workspace>());
        UnitOfWork.Projects.GenerateProjectKey(Arg.Any<string>(), Arg.Any<int>(), TestContext.Current.CancellationToken).Returns("key");

        await Handler.Handle(new CreateWorkspaceCommand(request), TestContext.Current.CancellationToken);

        await UnitOfWork.Received(3).CompleteAsync(TestContext.Current.CancellationToken);
    }
}
