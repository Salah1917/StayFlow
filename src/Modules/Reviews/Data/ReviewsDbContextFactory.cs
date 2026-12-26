using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StayFlow.Modules.Reviews.Data;

public sealed class ReviewsDbContextFactory : IDesignTimeDbContextFactory<ReviewsDbContext>
{
    public ReviewsDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ReviewsDbContext>()
            .UseSqlServer(
                "Server=localhost,1433;Database=StayFlowDesign;User Id=sa;Password=StayFlow_Change_Me_123;TrustServerCertificate=True;",
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", ReviewsDbContext.SchemaName))
            .Options);
}
