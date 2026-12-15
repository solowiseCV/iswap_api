using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using ISwaps.API.Filters;
using ISwaps.API.Hubs;
using ISwaps.Application;
using ISwaps.Application.Abstractions.Conversations;
using ISwaps.Infrastructure;
using ISwaps.Infrastructure.Health;
using ISwaps.Infrastructure.Notifications;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi.Models;

namespace ISwaps.API.Extensions;

public static class ApiServiceCollectionExtensions
{
    public static IServiceCollection AddApiServices(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddCors(options => options.AddPolicy("Frontend", policy =>
        {
            var origins = ParseCorsOrigins(configuration["CORS_ALLOWED_ORIGINS"], environment.IsDevelopment());
            if (origins.Length > 0) policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
        }));
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
            context.ProblemDetails.Instance = context.HttpContext.Request.Path);
        services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddControllers().AddJsonOptions(options =>
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddSignalR();
        services.AddSingleton<IConversationMessagePublisher, SignalRConversationMessagePublisher>();

        var keysPath = configuration["DATA_PROTECTION_KEYS_PATH"];
        if (!string.IsNullOrWhiteSpace(keysPath))
            services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));

        services.AddApiRateLimiting();
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "iSwaps API", Version = "v1" });
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer",
                BearerFormat = "JWT", In = ParameterLocation.Header, Description = "JWT bearer access token."
            });
            options.OperationFilter<AuthorizeOperationFilter>();
            var xmlFile = $"{typeof(Program).Assembly.GetName().Name}.xml";
            options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, xmlFile));
        });
        services.AddApplication();
        services.AddInfrastructure(configuration, environment.IsDevelopment());
        return services;
    }

    private static void AddApiRateLimiting(this IServiceCollection services) => services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
        options.AddPolicy("recovery", context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 5, Window = TimeSpan.FromMinutes(15), QueueLimit = 0, AutoReplenishment = true }));
        options.OnRejected = async (context, token) =>
        {
            var response = context.HttpContext.Response;
            response.ContentType = "application/problem+json";
            await JsonSerializer.SerializeAsync(response.Body, new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc6585#section-4", Title = "Too Many Requests",
                Status = StatusCodes.Status429TooManyRequests, Detail = "Too many requests. Try again later.",
                Instance = context.HttpContext.Request.Path
            }, cancellationToken: token);
        };
    });

    private static string[] ParseCorsOrigins(string? configured, bool development)
    {
        var origins = (configured ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var origin in origins)
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || (!development && uri.Scheme != Uri.UriSchemeHttps) || string.IsNullOrEmpty(uri.Host)
                || !string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/"
                || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)
                || !origin.TrimEnd('/').Equals(uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"CORS origin '{origin}' must be an HTTP(S) origin without a path, query, or fragment.");
        return origins;
    }
}
