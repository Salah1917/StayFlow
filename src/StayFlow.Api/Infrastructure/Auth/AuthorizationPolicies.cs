using Microsoft.AspNetCore.Authorization;

namespace StayFlow.Api.Infrastructure.Auth;

public static class AuthorizationPolicies
{
    public const string Admin = "Admin";
    public const string Host = "Host";
    public const string Guest = "Guest";

    public static IServiceCollection AddStayFlowAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(Admin, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim("role", "admin") ||
                    context.User.IsInRole("admin")));

            options.AddPolicy(Host, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim("role", "host") ||
                    context.User.HasClaim("role", "admin") ||
                    context.User.IsInRole("host") ||
                    context.User.IsInRole("admin")));

            options.AddPolicy(Guest, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    context.User.HasClaim("role", "guest") ||
                    context.User.HasClaim("role", "host") ||
                    context.User.HasClaim("role", "admin") ||
                    context.User.IsInRole("guest") ||
                    context.User.IsInRole("host") ||
                    context.User.IsInRole("admin")));
        });

        return services;
    }
}
