using System.Text.Json;
using System.Threading;
using Hangfire;
using ISwaps.API.Extensions;
using ISwaps.API.Filters;
using ISwaps.API.Hubs;
using ISwaps.API.Middleware;
using ISwaps.Infrastructure;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Notifications;
using ISwaps.Infrastructure.Subscriptions;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    var envPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "..", ".env"));
    if (File.Exists(envPath))
    {
        DotNetEnv.Env.Load(envPath);
        builder.Configuration.AddEnvironmentVariables();
    }
}

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
builder.Services.AddApiServices(builder.Configuration, builder.Environment);

var app = builder.Build();
app.ValidateApiConfiguration();
app.UseConfiguredForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

await app.SeedApplicationDataAsync();
if (app.Environment.IsDevelopment()) app.UseDeveloperExceptionPage();
else app.UseExceptionHandler();
app.UseApiStatusCodePages();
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

app.MapApiEndpoints();
app.ConfigureBackgroundJobs();
app.Run();

public partial class Program { }
