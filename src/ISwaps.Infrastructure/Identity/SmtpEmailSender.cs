using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Encodings.Web;
using ISwaps.Application.Abstractions.Accounts;
using Microsoft.Extensions.Logging;

namespace ISwaps.Infrastructure.Identity;

public sealed class SmtpEmailSender(
    EmailDeliveryOptions options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public Task SendEmailVerificationAsync(
        string email,
        string displayName,
        string verificationCode,
        CancellationToken cancellationToken)
    {
        if (options.LogVerificationCode)
        {
            logger.LogWarning(
                "Development-only email verification code for {Email}: {Code}",
                email,
                verificationCode);
        }

        var safeName = HtmlEncoder.Default.Encode(displayName);
        var safeCode = HtmlEncoder.Default.Encode(verificationCode);
        return SendAsync(
            email,
            "Verify your iSwaps email address",
            $"Hi {displayName},\n\nEnter this six-digit code to verify your iSwaps email address:\n\n{verificationCode}\n\nIf you did not create this account, you can ignore this email.",
            $"<p>Hi {safeName},</p><p>Enter this six-digit code to verify your iSwaps email address:</p><p style=\"font-size: 24px; font-weight: bold; letter-spacing: 6px\">{safeCode}</p><p>If you did not create this account, you can ignore this email.</p>",
            cancellationToken);
    }

    public Task SendPasswordResetAsync(
        string email,
        string displayName,
        string resetToken,
        CancellationToken cancellationToken)
    {
        var link = BuildFrontendLink("/reset-password", email, resetToken);
        var safeName = HtmlEncoder.Default.Encode(displayName);
        var safeLink = HtmlEncoder.Default.Encode(link);
        return SendAsync(
            email,
            "Reset your iSwaps password",
            $"Hi {displayName},\n\nUse this link to choose a new iSwaps password:\n{link}\n\nIf you did not request a password reset, you can ignore this email.",
            $"<p>Hi {safeName},</p><p>Use the link below to choose a new iSwaps password.</p><p><a href=\"{safeLink}\">Reset password</a></p><p>If the button does not work, copy this link into your browser:</p><p><a href=\"{safeLink}\">{safeLink}</a></p><p>If you did not request a password reset, you can ignore this email.</p>",
            cancellationToken);
    }

    private string BuildFrontendLink(string path, string email, string token)
    {
        var url = new Uri(options.FrontendBaseUri!, path);
        var builder = new UriBuilder(url)
        {
            Query = $"email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}"
        };
        return builder.Uri.ToString();
    }

    private async Task SendAsync(
        string recipient,
        string subject,
        string plainTextBody,
        string htmlBody,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var message = new MailMessage
        {
            From = new MailAddress(options.FromAddress!, options.FromName),
            Subject = subject,
            Body = plainTextBody,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        message.To.Add(new MailAddress(recipient));
        message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, "text/html"));

        using var client = new SmtpClient(options.SmtpHost!, options.SmtpPort)
        {
            EnableSsl = options.SmtpEnableSsl,
            UseDefaultCredentials = false
        };
        if (options.SmtpUsername is not null && options.SmtpPassword is not null)
        {
            client.Credentials = new NetworkCredential(options.SmtpUsername, options.SmtpPassword);
        }

        await client.SendMailAsync(message);
    }
}
