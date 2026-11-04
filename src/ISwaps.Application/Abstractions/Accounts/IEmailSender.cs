namespace ISwaps.Application.Abstractions.Accounts;

public interface IEmailSender
{
    Task SendEmailVerificationAsync(
        string email,
        string displayName,
        string verificationLink,
        CancellationToken cancellationToken);

    Task SendPasswordResetAsync(
        string email,
        string displayName,
        string resetLink,
        CancellationToken cancellationToken);
}
