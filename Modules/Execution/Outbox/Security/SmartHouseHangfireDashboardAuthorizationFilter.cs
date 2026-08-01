using Hangfire.Dashboard;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace SmartHouse.Modules.Execution.Outbox.Security;

public sealed class SmartHouseHangfireDashboardAuthorizationFilter : IDashboardAuthorizationFilter
{
    private readonly HangfireDashboardSecurityOptions _options;
    private readonly IWebHostEnvironment _environment;
    public SmartHouseHangfireDashboardAuthorizationFilter(IOptions<HangfireDashboardSecurityOptions> options,IWebHostEnvironment environment)
    {
        _options = options.Value;
        _environment = environment;
    }

    public bool Authorize(
        DashboardContext context)
    {
        if (!_options.Enabled)
            return false;

        var httpContext = context.GetHttpContext();

        if (_environment.IsDevelopment() &&
            _options.AllowLocalRequestsInDevelopment &&
            IsLocalRequest(httpContext))
        {
            return true;
        }

        var user = httpContext.User;

        if (user.Identity?.IsAuthenticated != true)
            return false;

        var userId =
            user.FindFirst("uid")?.Value ??
            user.FindFirst(
                ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrWhiteSpace(userId))
            return false;

        return _options.AllowedUserIds
            .Where(value =>
                !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Contains(
                userId.Trim(),
                StringComparer.OrdinalIgnoreCase);
    }

    private static bool IsLocalRequest(
        HttpContext context)
    {
        var remote = context.Connection.RemoteIpAddress;
        var local = context.Connection.LocalIpAddress;

        if (remote is null)
            return true;

        if (System.Net.IPAddress.IsLoopback(remote))
            return true;

        return local is not null &&
               remote.Equals(local);
    }
}
