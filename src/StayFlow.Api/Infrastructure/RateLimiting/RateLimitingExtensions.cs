using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;

namespace StayFlow.Api.Infrastructure.RateLimiting;

public static class RateLimitingExtensions
{
    public const string AuthPolicy = "auth";
    public const string BookingPolicy = "booking";
    public const string ChatPolicy = "chat";
    public const string WritePolicy = "write";

    public static IServiceCollection AddStayFlowRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                }
                else
                {
                    context.HttpContext.Response.Headers.RetryAfter = "60";
                }

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = ReasonPhrases.GetReasonPhrase(StatusCodes.Status429TooManyRequests),
                    Detail = "Too many requests. Please slow down and try again later.",
                    Instance = context.HttpContext.Request.Path
                };
                problem.Extensions["code"] = "rate_limit_exceeded";

                await context.HttpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
            };

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetUserOrIpKey(httpContext),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 100,
                        Window = TimeSpan.FromMinutes(1)
                    }));

            options.AddPolicy(AuthPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetIpKey(httpContext),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1)
                    }));

            options.AddPolicy(BookingPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetUserOrIpKey(httpContext),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 20,
                        Window = TimeSpan.FromMinutes(1)
                    }));

            options.AddPolicy(ChatPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetUserOrIpKey(httpContext),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 20,
                        Window = TimeSpan.FromSeconds(10)
                    }));

            options.AddPolicy(WritePolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: GetUserOrIpKey(httpContext),
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 60,
                        Window = TimeSpan.FromMinutes(1)
                    }));
        });

        return services;
    }

    private static string GetIpKey(HttpContext httpContext) =>
        httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()
        ?? httpContext.Connection.RemoteIpAddress?.ToString()
        ?? "unknown";

    private static string GetUserOrIpKey(HttpContext httpContext) =>
        httpContext.User.Identity?.IsAuthenticated == true
            ? $"user:{httpContext.User.FindFirstValue("user_id") ?? httpContext.User.FindFirstValue("sub") ?? "authenticated"}"
            : $"ip:{GetIpKey(httpContext)}";
}
