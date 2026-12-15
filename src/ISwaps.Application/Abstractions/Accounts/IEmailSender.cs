namespace ISwaps.Application.Abstractions.Accounts;

public interface IEmailSender
{
    Task SendEmailVerificationAsync(
        string email,
        string displayName,
        string verificationCode,
        CancellationToken cancellationToken);

    Task SendPasswordResetAsync(
        string email,
        string displayName,
        string resetToken,
        CancellationToken cancellationToken);
}
