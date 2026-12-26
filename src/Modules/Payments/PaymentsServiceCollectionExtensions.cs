using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StayFlow.Modules.Payments.Data;
using StayFlow.Modules.Payments.Services;
using StayFlow.SharedKernel.Booking;
using StayFlow.SharedKernel.Correlation;
using StayFlow.SharedKernel.Observability;
using StayFlow.SharedKernel.Outbox;
using StayFlow.SharedKernel.Payments;

namespace StayFlow.Modules.Payments;

public static class PaymentsServiceCollectionExtensions
{
    public static IServiceCollection AddPaymentsModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=StayFlowDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;";

        services.AddDbContext<PaymentsDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", PaymentsDbContext.SchemaName)));

        services.Configure<PaymentsOptions>(configuration.GetSection(PaymentsOptions.SectionName));

        services.TryAddSingleton<IPaymentGateway, StubPaymentGateway>();
        services.TryAddSingleton<IWebhookSignatureVerifier, StripeWebhookSignatureVerifier>();
        services.TryAddSingleton<IRefundProcessor, StubRefundProcessor>();
        services.AddScoped<IWebhookEventStore, DbWebhookEventStore>();

        services.AddScoped<IPaymentsRepository, PaymentsRepository>();
        services.AddScoped<PaymentsManager>();
        services.AddScoped<IPaymentsApi>(provider => provider.GetRequiredService<PaymentsManager>());
        services.AddScoped<PaymentsLifecycleJobs>();

        services.TryAddScoped<IBookingPaymentSeam, DefaultBookingPaymentSeamStub>();
        services.TryAddScoped<IHostPayoutMethodReader, DefaultHostPayoutMethodReaderStub>();
        services.TryAddScoped<IPayoutProvider, DefaultPayoutProviderStub>();
        services.TryAddScoped<IOutboxStore, NullOutboxStore>();
        services.TryAddScoped<IOutboxJobScheduler, NullOutboxJobScheduler>();
        services.TryAddSingleton<IOutboxEventSerializer, SystemTextOutboxEventSerializer>();
        services.TryAddSingleton<IEscrowMetrics, NullEscrowMetrics>();
        services.TryAddSingleton<ICorrelationContext, CorrelationContext>();

        services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(PaymentsDbContext).Assembly));

        return services;
    }
}
