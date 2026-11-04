using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using ISwaps.Application;
using ISwaps.Infrastructure;
using ISwaps.Infrastructure.Health;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Notifications;
using ISwaps.Infrastructure.Subscriptions;
using ISwaps.Application.Abstractions.Subscriptions;
using ISwaps.Application.Abstractions.Conversations;
using ISwaps.API.Filters;
using ISwaps.API.Hubs;
using ISwaps.API.Middleware;
using Hangfire;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    var envPath = Path.GetFullPath(
        Path.Combine(builder.Environment.ContentRootPath, "..", "..", ".env"));

    if (File.Exists(envPath))
    {
        DotNetEnv.Env.Load(envPath);
        builder.Configuration.AddEnvironmentVariables();
    }
}

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

var corsOrigins = ParseCorsOrigins(
    builder.Configuration["CORS_ALLOWED_ORIGINS"],
    builder.Environment.IsDevelopment());
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
{
    if (corsOrigins.Length > 0)
    {
        policy.WithOrigins(corsOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    }
}));
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Instance = context.HttpContext.Request.Path;
});
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSignalR();
builder.Services.AddSingleton<IConversationMessagePublisher, SignalRConversationMessagePublisher>();
var dataProtectionKeysPath = builder.Configuration["DATA_PROTECTION_KEYS_PATH"];
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));
}
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.AddPolicy("recovery", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        var response = context.HttpContext.Response;
        response.ContentType = "application/problem+json";
        await JsonSerializer.SerializeAsync(response.Body, new ProblemDetails
        {
            Type = "https://tools.ietf.org/html/rfc6585#section-4",
            Title = "Too Many Requests",
            Status = StatusCodes.Status429TooManyRequests,
            Detail = "Too many requests. Try again later.",
            Instance = context.HttpContext.Request.Path
        }, cancellationToken: cancellationToken);
    };
});
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "iSwaps API",
        Version = "v1"
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT bearer access token."
    });
    options.OperationFilter<AuthorizeOperationFilter>();
    var xmlFile = $"{typeof(Program).Assembly.GetName().Name}.xml";
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, xmlFile));
});
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment());

var app = builder.Build();

ValidateAllowedHosts(
    app.Configuration["AllowedHosts"],
    app.Environment.IsDevelopment());

var knownProxyAddresses = app.Configuration
    .GetSection("ForwardedHeaders:KnownProxies")
    .Get<string[]>() ?? [];
if (knownProxyAddresses.Length > 0)
{
    var forwardedHeadersOptions = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        ForwardLimit = 1
    };
    foreach (var address in knownProxyAddresses)
    {
        if (!System.Net.IPAddress.TryParse(address, out var proxyAddress))
        {
            throw new InvalidOperationException(
                $"ForwardedHeaders:KnownProxies contains an invalid IP address: '{address}'.");
        }

        forwardedHeadersOptions.KnownProxies.Add(proxyAddress);
    }

    app.UseForwardedHeaders(forwardedHeadersOptions);
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

await using (var scope = app.Services.CreateAsyncScope())
{
    var adminRoleBootstrapper = scope.ServiceProvider.GetRequiredService<AdminRoleBootstrapper>();
    await adminRoleBootstrapper.AssignConfiguredAdminAsync(
        app.Configuration["ADMIN_BOOTSTRAP_EMAIL"]);
    var subscriptionPlanSeeder = scope.ServiceProvider.GetRequiredService<SubscriptionPlanSeeder>();
    await subscriptionPlanSeeder.SeedAsync(CancellationToken.None);
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseRateLimiter();
app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = async (context, report) =>
    {
        context.Response.ContentType = "application/json";
        await JsonSerializer.SerializeAsync(context.Response.Body, new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                description = entry.Value.Description
            })
        }, cancellationToken: context.RequestAborted);
    }
});
app.MapControllers();
app.MapHub<ChatHub>("/hubs/chat").RequireAuthorization();

var hangfireEnabled = app.Configuration.GetValue<bool?>("HANGFIRE_ENABLED")
    ?? (!app.Environment.IsDevelopment()
        && DatabaseConfiguration.GetConnectionString(app.Configuration) is not null);
if (hangfireEnabled
    && !string.IsNullOrWhiteSpace(DatabaseConfiguration.GetConnectionString(app.Configuration)))
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = [new HangfireAdminAuthorizationFilter()]
    });
    RecurringJob.AddOrUpdate<NotificationBackgroundJobs>(
        "subscription-expiry",
        jobs => jobs.ExpireSubscriptionsAsync(CancellationToken.None),
        "*/5 * * * *");
    RecurringJob.AddOrUpdate<NotificationBackgroundJobs>(
        "subscription-expiry-reminders",
        jobs => jobs.SendSubscriptionExpiryRemindersAsync(CancellationToken.None),
        "0 */6 * * *");
}

app.Run();

static string[] ParseCorsOrigins(string? configuredOrigins, bool isDevelopment)
{
    var origins = (configuredOrigins ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    foreach (var origin in origins)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || (!isDevelopment && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !origin.TrimEnd('/').Equals(
                uri.GetLeftPart(UriPartial.Authority),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"CORS origin '{origin}' must be an HTTP(S) origin without a path, query, or fragment.");
        }
    }

    return origins;
}

static void ValidateAllowedHosts(string? configuredHosts, bool isDevelopment)
{
    if (isDevelopment)
    {
        return;
    }

    var hosts = (configuredHosts ?? string.Empty)
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (hosts.Length == 0
        || hosts.Any(host => host == "*")
        || hosts.All(host =>
            host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
            || host.Equals("[::1]", StringComparison.OrdinalIgnoreCase)))
    {
        throw new InvalidOperationException(
            "Production must configure AllowedHosts with one or more non-local API host names and no global wildcard.");
    }
}

public partial class Program
{
}
