using Netptune.Data.Contexts;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

public sealed class CommentEventSeeder : ISeeder
{
    public Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var mentionsByComment = context.CommentMentions.ToLookup(
            mention => mention.Comment,
            ReferenceEqualityComparer.Instance);
        var records = context.Comments
            .Select(comment =>
            {
                var mentionedUserIds = mentionsByComment[comment].Select(mention => mention.UserId).ToList();

                return SeedEvents.CommentCreated(context, comment, mentionedUserIds);
            })
            .ToList();

        context.EventRecords.AddRange(records);

        return Task.CompletedTask;
    }
}
