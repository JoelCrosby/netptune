using Netptune.Core.Encoding;
using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Core.Meta;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class BoardSeeder : ISeeder
{
    private const string DefaultColor = "blue";

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        context.Boards.AddRange(context.Projects.Select((project, i) =>
        {
            var contributors = context.ContributorsFor(project.Workspace!);

            return new Board
            {
                Name = project.Name,
                Identifier = project.Name.ToUrlSlug(),
                BoardType = BoardType.Default,
                MetaInfo = new BoardMeta
                {
                    Color = project.MetaInfo?.Color
                        ?? project.Workspace?.MetaInfo?.Color
                        ?? DefaultColor,
                },
                Owner = contributors[i % contributors.Count],
                Project = project,
                Workspace = project.Workspace,
            };
        }));

        await dbContext.Boards.AddRangeAsync(context.Boards, ct);
    }
}
