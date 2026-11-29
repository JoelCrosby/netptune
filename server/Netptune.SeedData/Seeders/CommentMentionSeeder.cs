using Netptune.Core.Entities;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

// The client writes a mention into the body as "@{displayName} " and sends the ids alongside, so the body
// and the CommentMention rows are written together here.
public sealed class CommentMentionSeeder : ISeeder
{
    private const int MentionedCommentPercent = 20;
    private const int LoginUserMentionPercent = 40;

    private static readonly string[] SingleMentionLines =
    [
        "{0} can you take a look when you get a chance?",
        "cc {0} since this touches the area you own.",
        "Looping in {0} for a second opinion.",
        "{0} would you mind reviewing the approach here?",
        "{0} this is the one we talked about in standup.",
    ];

    private static readonly string[] PairMentionLines =
    [
        "{0} {1} could you two sync on this before planning?",
        "cc {0} and {1} so nobody is surprised by the change.",
    ];

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var random = new Random(11);
        var loginUser = context.Users[0];

        foreach (var comment in context.Comments)
        {
            var isMentioned = random.Next(100) < MentionedCommentPercent;

            if (!isMentioned)
            {
                continue;
            }

            var workspace = context.Workspaces.Single(item => item.Id == comment.WorkspaceId);
            var candidates = context.UsersFor(workspace).Where(user => user != comment.Owner).ToList();
            var mentionCount = random.Next(100) < 75 ? 1 : 2;
            var mentioned = PickMentioned(random, candidates, loginUser, mentionCount);

            comment.Body = $"{comment.Body.TrimEnd()}\n\n{MentionLine(random, mentioned)}";

            var mentions = mentioned.Select(user => new CommentMention
            {
                Comment = comment,
                UserId = user.Id,
                WorkspaceId = comment.WorkspaceId,
                CreatedAt = comment.CreatedAt,
                CreatedByUserId = comment.Owner!.Id,
            });

            context.CommentMentions.AddRange(mentions);
        }

        await dbContext.CommentMentions.AddRangeAsync(context.CommentMentions, ct);
    }

    private static List<AppUser> PickMentioned(Random random, List<AppUser> candidates, AppUser loginUser, int count)
    {
        var prefersLoginUser = candidates.Contains(loginUser) && random.Next(100) < LoginUserMentionPercent;
        var others = candidates.Where(user => user != loginUser).OrderBy(_ => random.Next()).ToList();
        List<AppUser> ordered = prefersLoginUser ? [loginUser, ..others] : others;

        return ordered.Take(count).ToList();
    }

    private static string MentionLine(Random random, List<AppUser> mentioned)
    {
        var tokens = mentioned.Select(user => $"@{user.DisplayName}").ToArray();

        if (tokens.Length == 1)
        {
            return string.Format(SingleMentionLines[random.Next(SingleMentionLines.Length)], tokens[0]);
        }

        return string.Format(PairMentionLines[random.Next(PairMentionLines.Length)], tokens[0], tokens[1]);
    }
}
