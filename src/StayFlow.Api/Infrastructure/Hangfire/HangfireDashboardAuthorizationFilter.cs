using Hangfire.Dashboard;

namespace StayFlow.Api.Infrastructure.Hangfire;

public sealed class HangfireDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();
        var user = httpContext.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        return user.HasClaim("role", "admin") || user.IsInRole("admin");
    }
}
