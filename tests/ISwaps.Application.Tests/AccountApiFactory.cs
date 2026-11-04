using System.Collections.Concurrent;
using ISwaps.Application.Abstractions.Accounts;
using ISwaps.Application.Abstractions.Conversations;
using ISwaps.Application.Abstractions.Listings;
using ISwaps.Application.Abstractions.Subscriptions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ISwaps.Application.Tests;

public sealed class AccountApiFactory : WebApplicationFactory<Program>
{
    private readonly IListingImageStorage? _listingImageStorage;
    private readonly IPaystackGateway? _paystackGateway;
    private readonly IConversationMessagePublisher? _conversationMessagePublisher;
    private readonly string? _corsAllowedOrigins;

    public CapturingEmailSender EmailSender { get; } = new();

    public AccountApiFactory(
        IListingImageStorage? listingImageStorage = null,
        IPaystackGateway? paystackGateway = null,
        IConversationMessagePublisher? conversationMessagePublisher = null,
        string? corsAllowedOrigins = null)
    {
        _listingImageStorage = listingImageStorage;
        _paystackGateway = paystackGateway;
        _conversationMessagePublisher = conversationMessagePublisher;
        _corsAllowedOrigins = corsAllowedOrigins;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        if (_corsAllowedOrigins is not null)
        {
            builder.UseSetting("CORS_ALLOWED_ORIGINS", _corsAllowedOrigins);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton(EmailSender);
            services.AddSingleton<IEmailSender>(provider =>
                provider.GetRequiredService<CapturingEmailSender>());
            if (_listingImageStorage is not null)
            {
                services.RemoveAll<IListingImageStorage>();
                services.AddSingleton(_listingImageStorage);
            }
            if (_paystackGateway is not null)
            {
                services.RemoveAll<IPaystackGateway>();
                services.AddSingleton(_paystackGateway);
            }
            if (_conversationMessagePublisher is not null)
            {
                services.RemoveAll<IConversationMessagePublisher>();
                services.AddSingleton(_conversationMessagePublisher);
            }
        });
    }
}

public sealed record CapturedEmail(string Email, string Token, string Kind);

public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<CapturedEmail> _messages = new();

    public Task SendEmailVerificationAsync(
        string email,
        string displayName,
        string verificationToken,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _messages.Enqueue(new CapturedEmail(email, verificationToken, "verification"));
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(
        string email,
        string displayName,
        string resetToken,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _messages.Enqueue(new CapturedEmail(email, resetToken, "password-reset"));
        return Task.CompletedTask;
    }

    public string GetLatestToken(string email, string kind) =>
        _messages.Last(message => message.Email == email && message.Kind == kind).Token;
}
