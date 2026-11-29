using Netptune.Core.Constants;
using Netptune.Core.Entities;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

public sealed class ReactionSeeder : ISeeder
{
    private const int ReactedCommentPercent = 35;

    private static readonly (string Value, int Weight)[] WeightedValues =
    [
        (ReactionValues.ThumbsUp, 40),
        (ReactionValues.Celebrate, 12),
        (ReactionValues.Heart, 12),
        (ReactionValues.Eyes, 12),
        (ReactionValues.Rocket, 10),
        (ReactionValues.Laugh, 8),
        (ReactionValues.Confused, 4),
        (ReactionValues.ThumbsDown, 2),
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var random = new Random(23);
        var latest = context.Now.AddMinutes(-5);

        foreach (var comment in context.Comments)
        {
            var isReacted = random.Next(100) < ReactedCommentPercent;

            if (!isReacted)
            {
                continue;
            }

            var workspace = context.Workspaces.Single(item => item.Id == comment.WorkspaceId);
            var reactors = context.ContributorsFor(workspace)
                .Where(user => user != comment.Owner)
                .OrderBy(_ => random.Next())
                .Take(1 + random.Next(3))
                .ToList();

            foreach (var (reactor, index) in reactors.Select((reactor, index) => (reactor, index)))
            {
                var reactedAt = comment.CreatedAt.AddMinutes(20 + index * 35 + random.Next(30));

                context.Reactions.Add(new Reaction
                {
                    Comment = comment,
                    Value = NextValue(random),
                    OwnerId = reactor.Id,
                    CreatedByUserId = reactor.Id,
                    WorkspaceId = comment.WorkspaceId,
                    CreatedAt = reactedAt > latest ? latest : reactedAt,
                });
            }
        }

        await dbContext.Reactions.AddRangeAsync(context.Reactions, ct);
    }

    private static string NextValue(Random random)
    {
        var roll = random.Next(WeightedValues.Sum(item => item.Weight));

        foreach (var (value, weight) in WeightedValues)
        {
            if (roll < weight)
            {
                return value;
            }

            roll -= weight;
        }

        return ReactionValues.ThumbsUp;
    }
}
