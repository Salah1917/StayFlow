using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Notifications.Data;
using StayFlow.Modules.Notifications.Services;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Notifications;

public static class NotificationsServiceCollectionExtensions
{
    public static IServiceCollection AddNotificationsModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<NotificationDbContext>(options => options.UseSqlServer(connectionString, sql =>
        {
            sql.MigrationsAssembly(typeof(NotificationDbContext).Assembly.FullName!);
            sql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications");
        }));

        services.TryAddSingleton<IClock, SystemClock>();
        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));

        var smtpHost = configuration.GetSection(SmtpOptions.SectionName).GetValue<string>(nameof(SmtpOptions.Host));
        if (!string.IsNullOrWhiteSpace(smtpHost))
        {
            services.AddTransient<IEmailSender, MailKitEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, InMemoryEmailSender>();
        }

        services.AddScoped<INotificationQueue, HangfireNotificationQueue>();
        services.AddScoped<NotificationEmailJob>();
        services.TryAddSingleton<INotificationDeliveryLog, InMemoryNotificationDeliveryLog>();
        services.TryAddSingleton<IUserEmailProvider, InMemoryUserEmailProvider>();
        services.TryAddSingleton<IRealtimeNotificationPusher, NoOpRealtimeNotificationPusher>();

        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<NotificationsManager>();
        services.AddScoped<INotificationsApi>(provider => provider.GetRequiredService<NotificationsManager>());

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(NotificationDbContext).Assembly));

        return services;
    }
}
