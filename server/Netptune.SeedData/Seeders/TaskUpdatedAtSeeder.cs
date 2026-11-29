using Netptune.Data.Contexts;
using Netptune.SeedData.Events;

namespace Netptune.SeedData.Seeders;

// Every save stamps a modified task's UpdatedAt with the time of the seed run, which would make every task look
// edited just now and keep the inactivity rules from ever matching. This puts back each task's last edit, after
// the last save so nothing stamps it again.
public sealed class TaskUpdatedAtSeeder : ISeeder
{
    private readonly ISeedSqlExecutor Sql;

    public TaskUpdatedAtSeeder(ISeedSqlExecutor sql)
    {
        Sql = sql;
    }

    public async Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct)
    {
        var taskIds = new int[context.Tasks.Count];
        var updatedAts = new DateTime[context.Tasks.Count];

        foreach (var (task, index) in context.Tasks.Select((task, index) => (task, index)))
        {
            var updatedAt = SeedTaskTimeline.LastUpdatedAt(context, task);
            var entry = dbContext.Entry(task);

            task.UpdatedAt = updatedAt;
            entry.Property(item => item.UpdatedAt).OriginalValue = updatedAt;
            entry.Property(item => item.UpdatedAt).IsModified = false;
            taskIds[index] = task.Id;
            updatedAts[index] = updatedAt;
        }

        await Sql.ExecuteAsync(
            $"""
            UPDATE project_tasks
            SET updated_at = changes.updated_at
            FROM unnest({taskIds}, {updatedAts}) AS changes(id, updated_at)
            WHERE project_tasks.id = changes.id
            """,
            ct);
    }
}
