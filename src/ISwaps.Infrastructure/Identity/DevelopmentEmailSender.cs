using ISwaps.Application.Abstractions.Accounts;
using Microsoft.Extensions.Logging;

namespace ISwaps.Infrastructure.Identity;

public sealed class DevelopmentEmailSender(ILogger<DevelopmentEmailSender> logger) : IEmailSender
{
    public Task SendEmailVerificationAsync(
        string email,
        string displayName,
        string verificationCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Development-only email verification code for {Email}: {Code}",
            email,
            verificationCode);
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(
        string email,
        string displayName,
        string resetToken,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogInformation(
            "Development-only password reset token for {Email}: {Token}",
            email,
            resetToken);
        return Task.CompletedTask;
    }
}
