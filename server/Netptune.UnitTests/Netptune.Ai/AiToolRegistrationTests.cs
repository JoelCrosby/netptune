using FluentAssertions;

using Mediator;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Netptune.Ai.Configuration;
using Netptune.Ai.Execution.ChangeHandlers;
using Netptune.Ai.Tools;
using Netptune.Core.Authorization;
using Netptune.Core.Services;
using Netptune.Core.Services.Ai;
using Netptune.Core.Services.Automations;
using Netptune.Core.SourceControl.Reading;
using Netptune.Core.UnitOfWork;

using NSubstitute;

using Xunit;

namespace Netptune.UnitTests.Netptune.Ai;

public class AiToolRegistrationTests
{
    [Fact]
    public void EveryProposedChange_ShouldHaveAChangeHandler()
    {
        using var provider = CreateProvider();

        var writeTools = provider.GetServices<IAiTool>().Where(tool => tool.Kind == AiToolKind.Write).ToList();
        var proposedChanges = writeTools.SelectMany(tool => tool.ProposedChanges).ToList();
        var handlerNames = provider.GetServices<IAiChangeHandler>().Select(handler => handler.ToolName).ToHashSet();
        var orphaned = proposedChanges.Where(change => !handlerNames.Contains(change)).ToList();

        writeTools.Should().NotBeEmpty("this guard is worthless if no write tools resolve");
        writeTools.Should().OnlyContain(tool => tool.ProposedChanges.Count > 0, "a write tool must propose something");
        orphaned.Should().BeEmpty("a proposed change without a handler can never be applied");
    }

    [Fact]
    public void EveryChangeHandler_ShouldHaveAToolThatProposesIt()
    {
        using var provider = CreateProvider();

        var proposedChanges = provider.GetServices<IAiTool>().SelectMany(tool => tool.ProposedChanges).ToHashSet();
        var handlers = provider.GetServices<IAiChangeHandler>().Select(handler => handler.ToolName).ToList();
        var orphaned = handlers.Where(name => !proposedChanges.Contains(name)).ToList();

        orphaned.Should().BeEmpty("a change handler no tool proposes is dead code");
    }

    [Fact]
    public void EveryProposedChange_ShouldHaveASingleProposer()
    {
        using var provider = CreateProvider();

        var proposedChanges = provider.GetServices<IAiTool>().SelectMany(tool => tool.ProposedChanges).ToList();

        proposedChanges.Should().OnlyHaveUniqueItems("applying a change asks its one proposer which permissions it needs");
    }

    [Fact]
    public void EveryTool_ShouldDeclareAtLeastOnePermission()
    {
        using var provider = CreateProvider();

        var tools = provider.GetServices<IAiTool>().ToList();
        var unguarded = tools.Where(tool => tool.RequiredPermissions.Count == 0).Select(tool => tool.Name).ToList();

        tools.Should().NotBeEmpty("this guard is worthless if no tools resolve");
        unguarded.Should().BeEmpty("a tool with no required permission is offered to every workspace member");
    }

    [Fact]
    public void TheRepositoryTools_ShouldBeReadTools_SoTaskReviewsOfferThem()
    {
        using var provider = CreateProvider();

        string[] repositoryTools =
        [
            "list_repositories",
            "list_repository_files",
            "read_repository_file",
            "search_repository_code",
            "list_repository_commits",
            "get_pull_request",
        ];

        var kindsByName = provider.GetServices<IAiTool>().ToDictionary(tool => tool.Name, tool => tool.Kind);
        var repositoryKinds = repositoryTools.Select(name => kindsByName.GetValueOrDefault(name, AiToolKind.Write));

        repositoryKinds.Should().OnlyContain(kind => kind == AiToolKind.Read, "a review only offers read tools");
    }

    [Fact]
    public void TheQuestionTool_ShouldBeTheOnlyOneThatEndsATurn()
    {
        using var provider = CreateProvider();

        var asking = provider.GetServices<IAiTool>()
            .Where(tool => tool.Kind == AiToolKind.Question)
            .Select(tool => tool.Name)
            .ToList();

        asking.Should().Equal(
            ["ask_question"],
            "the runner stops the turn on a pending question, so a second asking tool would be unreachable");
    }

    [Fact]
    public void TheQuestionTool_ShouldBeOfferedToEveryMember()
    {
        using var provider = CreateProvider();

        var tool = provider.GetServices<IAiTool>().Single(item => item.Kind == AiToolKind.Question);
        var viewerPermissions = WorkspaceRolePermissions.GetDefaultPermissions(WorkspaceRole.Viewer);

        tool.RequiredPermissions.Should().BeSubsetOf(
            viewerPermissions,
            "a viewer can chat with the assistant, so it must be able to ask them something");
    }

    [Fact]
    public void EveryToolName_ShouldBeUnique()
    {
        using var provider = CreateProvider();

        var names = provider.GetServices<IAiTool>().Select(tool => tool.Name).ToList();

        names.Should().OnlyHaveUniqueItems();
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(Substitute.For<IMediator>());
        services.AddSingleton(Substitute.For<INetptuneUnitOfWork>());
        services.AddSingleton(Substitute.For<IIdentityService>());
        services.AddSingleton(Substitute.For<IAiCredentialProtector>());
        services.AddSingleton(Substitute.For<IAiExecutionContext>());
        services.AddSingleton(Substitute.For<ISourceControlReader>());
        services.AddSingleton(Substitute.For<IAutomationActionRegistry>());
        services.AddNetptuneAi(configuration, isDevelopment: false);

        return services.BuildServiceProvider();
    }
}
