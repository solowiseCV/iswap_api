using ISwaps.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ISwaps.Infrastructure.Health;

public sealed class DatabaseHealthCheck(
    IConfiguration configuration,
    IServiceProvider serviceProvider) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (DatabaseConfiguration.GetConnectionString(configuration) is null)
        {
            return HealthCheckResult.Unhealthy(
                "The ConnectionStrings:Database configuration value is not set.");
        }

        var dbContext = serviceProvider.GetRequiredService<AppDbContext>();
        var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);

        return canConnect
            ? HealthCheckResult.Healthy("Database connection succeeded.")
            : HealthCheckResult.Unhealthy("Database connection failed.");
    }
}
