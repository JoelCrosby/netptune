using Netptune.Core.Entities;
using Netptune.Core.Events;
using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

// Event rows cannot be updated once written, so the whole ledger is written here in one go, once every seeder
// has added its events. EventRecordRepository numbers each canonical event within its subject and keeps the last
// number in event_stream_heads, so live appends carry on from where the seeded history ends. Legacy activity rows
// go in unnumbered, as ActivityHandler and NotifyTaskAssigneesHandler add them.
public sealed class EventLedgerSeeder : ISeeder
{
    private sealed record EventSubject(int WorkspaceId, string SubjectType, string SubjectId);

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var streams = context.EventRecords
            .Where(IsSequenced)
            .GroupBy(record => new EventSubject(record.WorkspaceId!.Value, record.SubjectType!, record.SubjectId!))
            .ToList();

        foreach (var stream in streams)
        {
            var ordered = stream.OrderBy(record => record.OccurredAt).ToList();

            for (var index = 0; index < ordered.Count; index++)
            {
                ordered[index].SubjectSequence = index + 1;
            }

            context.EventStreamHeads.Add(new EventStreamHead
            {
                WorkspaceId = stream.Key.WorkspaceId,
                SubjectType = stream.Key.SubjectType,
                SubjectId = stream.Key.SubjectId,
                CurrentSequence = ordered.Count,
            });
        }

        var ledgerInTimeOrder = context.EventRecords.OrderBy(record => record.OccurredAt).ToList();

        await dbContext.EventRecords.AddRangeAsync(ledgerInTimeOrder, ct);
        await dbContext.EventStreamHeads.AddRangeAsync(context.EventStreamHeads, ct);
    }

    private static bool IsSequenced(EventRecord record)
    {
        var hasSubject = record.WorkspaceId.HasValue && record.SubjectType is not null && record.SubjectId is not null;
        var isLegacyActivity = record.EventKey == EventKeys.EntityActivityRecorded;

        return hasSubject && !isLegacyActivity;
    }
}
