using Microsoft.EntityFrameworkCore.Design;

namespace Netptune.Data.Contexts;

public sealed class DesignTimeDataContextFactory : IDesignTimeDbContextFactory<DataContext>
{
    public DataContext CreateDbContext(string[] args)
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

        return new DataContext();
    }
}
