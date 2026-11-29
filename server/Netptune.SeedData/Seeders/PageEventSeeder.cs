using Netptune.Core.Entities;
using Netptune.Core.Enums;
using Netptune.Data.Contexts;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

public sealed class PageEventSeeder : ISeeder
{
    public Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var records = context.Pages.SelectMany(page => EventsOf(context, page)).ToList();

        context.EventRecords.AddRange(records);

        return Task.CompletedTask;
    }

    private static IEnumerable<EventRecord> EventsOf(SeedContext context, Page page)
    {
        var creation = new SeedEventOccurrence(page.CreatedByUserId!, page.CreatedAt);
        var edits = context.PageVersions
            .Where(version => version.PageId == page.Id && version.Revision > 1)
            .OrderBy(version => version.Revision)
            .Select(version => new SeedEventOccurrence(version.CreatedByUserId, version.CreatedAt));

        yield return SeedEvents.PageActivity(context, page, ActivityType.Create, creation);

        foreach (var edit in edits)
        {
            yield return SeedEvents.PageActivity(context, page, ActivityType.Modify, edit);
        }

        if (page.IsDeleted)
        {
            var archive = new SeedEventOccurrence(page.DeletedByUserId!, page.UpdatedAt!.Value);

            yield return SeedEvents.PageActivity(context, page, ActivityType.Delete, archive);
        }
    }
}
