using Netptune.Data.Contexts;

namespace Netptune.SeedData;

public interface ISeeder
{
    Task SeedAsync(DataContext dbContext, SeedContext context, CancellationToken ct);
}
