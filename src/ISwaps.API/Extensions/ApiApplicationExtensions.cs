using System.Net;
using System.Threading;
using Hangfire;
using ISwaps.API.Filters;
using ISwaps.API.Hubs;
using ISwaps.Infrastructure;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Listings;
using ISwaps.Infrastructure.Notifications;
using ISwaps.Infrastructure.Subscriptions;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;

namespace ISwaps.API.Extensions;

public static class ApiApplicationExtensions
{
    public static void ValidateApiConfiguration(this WebApplication app)
    {
        var configured = app.Configuration["AllowedHosts"];
        if (app.Environment.IsDevelopment()) return;
        var hosts = (configured ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (hosts.Length == 0 || hosts.Any(host => host == "*") || hosts.All(host =>
            host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
            || host.Equals("[::1]", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Production must configure AllowedHosts with one or more non-local API host names and no global wildcard.");
    }

    public static void UseConfiguredForwardedHeaders(this WebApplication app)
    {
        var proxies = app.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        if (proxies.Length == 0) return;
        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, ForwardLimit = 1 };
        foreach (var address in proxies)
        {
            if (!IPAddress.TryParse(address, out var proxy)) throw new InvalidOperationException($"ForwardedHeaders:KnownProxies contains an invalid IP address: '{address}'.");
            options.KnownProxies.Add(proxy);
        }
        app.UseForwardedHeaders(options);
    }

    public static async Task SeedApplicationDataAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AdminRoleBootstrapper>().AssignConfiguredAdminAsync(app.Configuration["ADMIN_BOOTSTRAP_EMAIL"]);
        await scope.ServiceProvider.GetRequiredService<SubscriptionPlanSeeder>().SeedAsync(CancellationToken.None);
        if (app.Environment.IsDevelopment())
        {
            await scope.ServiceProvider.GetRequiredService<DevelopmentListingSeeder>().SeedAsync(CancellationToken.None);
        }
    }

    public static void MapApiEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready"),
            ResponseWriter = async (context, report) =>
            {
                context.Response.ContentType = "application/json";
                await System.Text.Json.JsonSerializer.SerializeAsync(context.Response.Body, new
                {
                    status = report.Status.ToString(),
                    checks = report.Entries.Select(entry => new { name = entry.Key, status = entry.Value.Status.ToString(), description = entry.Value.Description })
                }, cancellationToken: context.RequestAborted);
            }
        });
        app.MapControllers();
        app.MapHub<ChatHub>("/hubs/chat").RequireAuthorization();
    }

    public static void ConfigureBackgroundJobs(this WebApplication app)
    {
        var connectionString = DatabaseConfiguration.GetConnectionString(app.Configuration);
        var enabled = app.Configuration.GetValue<bool?>("HANGFIRE_ENABLED") ?? (!app.Environment.IsDevelopment() && connectionString is not null);
        if (!enabled || string.IsNullOrWhiteSpace(connectionString)) return;
        app.UseHangfireDashboard("/hangfire", new DashboardOptions { Authorization = [new HangfireAdminAuthorizationFilter()] });
        RecurringJob.AddOrUpdate<NotificationBackgroundJobs>("subscription-expiry", jobs => jobs.ExpireSubscriptionsAsync(CancellationToken.None), "*/5 * * * *");
        RecurringJob.AddOrUpdate<NotificationBackgroundJobs>("subscription-expiry-reminders", jobs => jobs.SendSubscriptionExpiryRemindersAsync(CancellationToken.None), "0 */6 * * *");
    }
}
