using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StayFlow.Modules.Messaging.Data;

public sealed class MessagingDbContextFactory : IDesignTimeDbContextFactory<MessagingDbContext>
{
    public MessagingDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MessagingDbContext>()
            .UseSqlServer(
                "Server=localhost,1433;Database=StayFlowDesign;User Id=sa;Password=StayFlow_Change_Me_123;TrustServerCertificate=True;",
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", MessagingDbContext.SchemaName))
            .Options);
}
