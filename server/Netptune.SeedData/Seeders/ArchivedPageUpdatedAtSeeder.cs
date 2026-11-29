using Netptune.Data.Contexts;

namespace Netptune.SeedData.Seeders;

// Archiving modifies the page, so the next save stamps its UpdatedAt with the time of the save rather than the
// archive time its Delete event carries. This puts the archive time back, after the last save.
public sealed class ArchivedPageUpdatedAtSeeder : ISeeder
{
    private readonly ISeedSqlExecutor Sql;

    public ArchivedPageUpdatedAtSeeder(ISeedSqlExecutor sql)
    {
        Sql = sql;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var archivedAt = PageLinkSeeder.ArchivedAt(context);
        var archivedPages = context.Pages.Where(page => page.IsDeleted).ToList();
        var pageIds = archivedPages.Select(page => page.Id).ToArray();

        foreach (var page in archivedPages)
        {
            var entry = dbContext.Entry(page);

            page.UpdatedAt = archivedAt;
            entry.Property(item => item.UpdatedAt).OriginalValue = archivedAt;
            entry.Property(item => item.UpdatedAt).IsModified = false;
        }

        await Sql.ExecuteAsync(
            $"""
            UPDATE pages
            SET updated_at = {archivedAt}
            WHERE id = ANY({pageIds})
            """,
            ct);
    }
}
