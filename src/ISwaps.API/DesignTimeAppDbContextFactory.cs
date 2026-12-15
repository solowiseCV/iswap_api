using ISwaps.Infrastructure.Persistence;
using ISwaps.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ISwaps.API;

/// <summary>Creates the application DbContext for EF design-time commands without starting the API host.</summary>
public sealed class DesignTimeAppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var apiDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
        var repositoryDirectory = Path.GetFullPath(Path.Combine(apiDirectory, "..", ".."));
        var environmentFile = Path.Combine(repositoryDirectory, ".env");
        if (File.Exists(environmentFile))
        {
            DotNetEnv.Env.Load(environmentFile);
        }

        var configuration = new ConfigurationBuilder()
            .SetBasePath(apiDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .AddUserSecrets<Program>(optional: true)
            .AddEnvironmentVariables()
            .Build();
        var connectionString = DatabaseConfiguration.GetConnectionString(configuration)
            ?? "Host=localhost;Database=iswaps_design;Username=postgres;Password=postgres";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new AppDbContext(options);
    }
}
