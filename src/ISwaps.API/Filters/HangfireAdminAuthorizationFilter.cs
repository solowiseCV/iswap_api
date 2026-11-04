using Hangfire.Dashboard;

namespace ISwaps.API.Filters;

public sealed class HangfireAdminAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context) =>
        context.GetHttpContext().User.Identity?.IsAuthenticated == true
        && context.GetHttpContext().User.IsInRole("Admin");
}
