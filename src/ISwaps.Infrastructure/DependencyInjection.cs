using ISwaps.Infrastructure.Persistence;
using ISwaps.Infrastructure.Identity;
using ISwaps.Application.Abstractions.Accounts;
using ISwaps.Application.Abstractions.Devices;
using ISwaps.Infrastructure.Devices;
using ISwaps.Application.Abstractions.Listings;
using ISwaps.Infrastructure.Listings;
using ISwaps.Application.Abstractions.Subscriptions;
using ISwaps.Infrastructure.Subscriptions;
using ISwaps.Application.Abstractions.Conversations;
using ISwaps.Infrastructure.Conversations;
using ISwaps.Application.Abstractions.Notifications;
using ISwaps.Application.Abstractions.Admin;
using ISwaps.Infrastructure.Notifications;
using ISwaps.Infrastructure.Admin;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using System.Text;

namespace ISwaps.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment)
    {
        var connectionString = DatabaseConfiguration.GetConnectionString(configuration);

        services.AddDbContext<AppDbContext>(options =>
        {
            if (connectionString is not null)
            {
                options.UseNpgsql(connectionString);
            }
        });

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Tokens.EmailConfirmationTokenProvider = TokenOptions.DefaultEmailProvider;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(options =>
            options.TokenLifespan = TimeSpan.FromHours(3));

        var jwtSettings = new JwtSettings
        {
            Issuer = configuration["JWT_ISSUER"] ?? configuration[$"{JwtSettings.SectionName}:Issuer"] ?? string.Empty,
            Audience = configuration["JWT_AUDIENCE"] ?? configuration[$"{JwtSettings.SectionName}:Audience"] ?? string.Empty,
            SigningKey = configuration["JWT_SIGNING_KEY"] ?? configuration[$"{JwtSettings.SectionName}:SigningKey"] ?? string.Empty
        };
        jwtSettings.Validate();
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(jwtSettings));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = true;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SigningKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        if (!string.IsNullOrEmpty(accessToken)
                            && context.Request.Path.StartsWithSegments("/hubs/chat"))
                        {
                            context.Token = accessToken;
                        }

                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var userIdClaim = context.Principal?.FindFirst(
                            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                        if (!Guid.TryParse(userIdClaim, out var userId))
                        {
                            context.Fail("The access token does not contain a valid user ID.");
                            return;
                        }

                        var userManager = context.HttpContext.RequestServices
                            .GetRequiredService<UserManager<ApplicationUser>>();
                        var user = await userManager.FindByIdAsync(userId.ToString());
                        if (user is null || user.IsDisabled || !user.EmailConfirmed)
                        {
                            context.Fail("The account is unavailable.");
                        }
                    }
                };
            });
        services.AddAuthorization(options =>
            options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin")));

        services.AddSingleton<JwtTokenService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IDeviceCatalogueService, DeviceCatalogueService>();
        services.AddScoped<AdminRoleBootstrapper>();
        services.AddScoped<IListingService, ListingService>();
        services.AddScoped<ISwapPreferenceService, SwapPreferenceService>();
        services.AddScoped<ISwapMatchingService, SwapMatchingService>();
        services.AddScoped<ISubscriptionService, SubscriptionService>();
        services.AddScoped<IConversationService, ConversationService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IAdminModerationService, AdminModerationService>();
        services.AddScoped<NotificationBackgroundJobs>();
        services.AddSingleton<ConversationRateLimiter>();
        services.AddScoped<SubscriptionPlanSeeder>();
        services.AddScoped<DevelopmentListingSeeder>();
        services.AddHttpClient<IPaystackGateway, PaystackGateway>();
        services.AddHttpClient<IListingImageStorage, CloudinaryListingImageStorage>();
        var hangfireEnabled = configuration.GetValue<bool?>("HANGFIRE_ENABLED")
            ?? (!isDevelopment && connectionString is not null);
        if (hangfireEnabled && !string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddHangfire(options =>
                options.UsePostgreSqlStorage(postgreSql =>
                    postgreSql.UseNpgsqlConnection(connectionString)));
            services.AddHangfireServer();
        }
        var emailDeliveryOptions = EmailDeliveryOptions.FromConfiguration(configuration, isDevelopment);
        if (emailDeliveryOptions.IsConfigured)
        {
            services.AddSingleton(emailDeliveryOptions);
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        }
        else if (isDevelopment)
        {
            services.AddSingleton<IEmailSender, DevelopmentEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, UnconfiguredEmailSender>();
        }

        return services;
    }
}

public static class DatabaseConfiguration
{
    public static string? GetConnectionString(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return connectionString;
        }

        var databaseUrl = configuration["DATABASE_URL"];
        if (!string.IsNullOrWhiteSpace(databaseUrl)
            && Uri.TryCreate(databaseUrl, UriKind.Absolute, out var databaseUri)
            && databaseUri.Scheme is "postgres" or "postgresql")
        {
            var usernamePassword = databaseUri.UserInfo.Split(':', 2);
            if (usernamePassword.Length == 2)
            {
                var databaseName = databaseUri.AbsolutePath.Trim('/');
                return new NpgsqlConnectionStringBuilder
                {
                    Host = databaseUri.Host,
                    Port = databaseUri.IsDefaultPort ? 5432 : databaseUri.Port,
                    Database = Uri.UnescapeDataString(databaseName),
                    Username = Uri.UnescapeDataString(usernamePassword[0]),
                    Password = Uri.UnescapeDataString(usernamePassword[1]),
                    SslMode = SslMode.Require
                }.ConnectionString;
            }
        }

        var database = configuration["POSTGRES_DB"];
        var username = configuration["POSTGRES_USER"];
        var password = configuration["POSTGRES_PASSWORD"];

        if (string.IsNullOrWhiteSpace(database)
            || string.IsNullOrWhiteSpace(username)
            || string.IsNullOrWhiteSpace(password))
        {
            return null;
        }

        var portValue = configuration["POSTGRES_PORT"];
        var port = string.IsNullOrWhiteSpace(portValue)
            ? 5432
            : int.Parse(portValue, System.Globalization.CultureInfo.InvariantCulture);

        return new NpgsqlConnectionStringBuilder
        {
            Host = configuration["POSTGRES_HOST"] ?? "localhost",
            Port = port,
            Database = database,
            Username = username,
            Password = password
        }.ConnectionString;
    }
}
