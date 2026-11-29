using Netptune.Core.Authorization;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class TaskPinSeeder : ISeeder
{
    private sealed record PinSeed(TaskPinScope Scope, string ProjectKey, int ScopeId);

    private static readonly PinSeed[] LoginUserPins =
    [
        new(TaskPinScope.User, "PAT", 14),
        new(TaskPinScope.User, "MOB", 16),
        new(TaskPinScope.User, "PAT", 10),
    ];

    private static readonly PinSeed[] AdminPins =
    [
        new(TaskPinScope.Board, "PAT", 12),
        new(TaskPinScope.Board, "PAT", 9),
        new(TaskPinScope.Project, "MOB", 15),
    ];

    private static readonly PinSeed[] WorkspacePins =
    [
        new(TaskPinScope.Workspace, "PAT", 20),
        new(TaskPinScope.Workspace, "DSH", 9),
        new(TaskPinScope.Workspace, "CMP", 9),
        new(TaskPinScope.Workspace, "INF", 15),
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var loginUser = context.Users[0];
        var acme = context.WorkspaceBySlug("acme-corp");
        var acmeAdmin = context.MemberWithRole(acme, WorkspaceRole.Admin);
        var pinnedAt = context.Now.AddDays(-12);
        var authoredPins = LoginUserPins
            .Select(seed => (Seed: seed, Author: loginUser))
            .Concat(AdminPins.Select(seed => (Seed: seed, Author: acmeAdmin)))
            .Concat(WorkspacePins.Select(seed => (Seed: seed, Author: loginUser)));

        foreach (var (pin, index) in authoredPins.Select((pin, index) => (pin, index)))
        {
            var task = context.TaskByKey(pin.Seed.ProjectKey, pin.Seed.ScopeId);
            var scopeEntityId = ScopeEntityIdFor(context, pin.Seed.Scope, task);
            var sortOrder = context.TaskPins.Count(existing =>
                existing.WorkspaceId == task.WorkspaceId &&
                existing.Scope == pin.Seed.Scope &&
                existing.ScopeEntityId == scopeEntityId);

            context.TaskPins.Add(new TaskPin
            {
                ProjectTaskId = task.Id,
                Scope = pin.Seed.Scope,
                ScopeEntityId = scopeEntityId,
                SortOrder = sortOrder,
                WorkspaceId = task.WorkspaceId,
                CreatedByUserId = pin.Author.Id,
                OwnerId = pin.Author.Id,
                CreatedAt = pinnedAt.AddHours(index * 7),
            });
        }

        await dbContext.TaskPins.AddRangeAsync(context.TaskPins, ct);
    }

    private static int ScopeEntityIdFor(SeedContext context, TaskPinScope scope, ProjectTask task)
    {
        return scope switch
        {
            TaskPinScope.Board => context.DefaultBoardOf(task.Project!).Id,
            TaskPinScope.Project => task.ProjectId!.Value,
            _ => task.WorkspaceId,
        };
    }
}
