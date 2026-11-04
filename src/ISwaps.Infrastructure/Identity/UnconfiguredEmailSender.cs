using ISwaps.Application.Abstractions.Accounts;

namespace ISwaps.Infrastructure.Identity;

public sealed class UnconfiguredEmailSender : IEmailSender
{
    public Task SendEmailVerificationAsync(
        string email,
        string displayName,
        string verificationToken,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException(
            "Email delivery is not configured. Configure a production IEmailSender before enabling account workflows.");

    public Task SendPasswordResetAsync(
        string email,
        string displayName,
        string resetToken,
        CancellationToken cancellationToken) =>
        throw new InvalidOperationException(
            "Email delivery is not configured. Configure a production IEmailSender before enabling account workflows.");
}
