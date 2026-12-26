using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StayFlow.Modules.Analytics.Data;

public sealed class AnalyticsDbContextFactory : IDesignTimeDbContextFactory<AnalyticsDbContext>
{
    public AnalyticsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AnalyticsDbContext>()
            .UseSqlServer(
                "Server=localhost,1433;Database=StayFlowDesign;User Id=sa;Password=StayFlow_Change_Me_123;TrustServerCertificate=True;",
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", AnalyticsDbContext.SchemaName))
            .Options);
}
