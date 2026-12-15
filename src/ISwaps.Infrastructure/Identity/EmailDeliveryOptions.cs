using System.Net.Mail;
using Microsoft.Extensions.Configuration;

namespace ISwaps.Infrastructure.Identity;

public sealed record EmailDeliveryOptions(
    string? SmtpHost,
    int SmtpPort,
    string? SmtpUsername,
    string? SmtpPassword,
    bool SmtpEnableSsl,
    string? FromAddress,
    string FromName,
    Uri? FrontendBaseUri,
    bool LogVerificationCode)
{
    public bool IsConfigured => SmtpHost is not null && FromAddress is not null && FrontendBaseUri is not null;
    public static EmailDeliveryOptions FromConfiguration(IConfiguration configuration, bool isDevelopment)
    {
        var host = NullIfWhiteSpace(configuration["EMAIL_SMTP_HOST"]);
        var username = NullIfWhiteSpace(configuration["EMAIL_SMTP_USERNAME"]);
        var password = NullIfWhiteSpace(configuration["EMAIL_SMTP_PASSWORD"]);
        var fromAddress = NullIfWhiteSpace(configuration["EMAIL_FROM_ADDRESS"]);
        var fromName = NullIfWhiteSpace(configuration["EMAIL_FROM_NAME"]) ?? "iSwaps";
        var frontendUrl = NullIfWhiteSpace(configuration["FRONTEND_BASE_URL"]);
        var logVerificationCode = configuration.GetValue<bool>("EMAIL_LOG_VERIFICATION_CODE");
        var hasEmailSettings = new[]
        {
            host, username, password, fromAddress, frontendUrl,
            NullIfWhiteSpace(configuration["EMAIL_FROM_NAME"]),
            NullIfWhiteSpace(configuration["EMAIL_SMTP_PORT"]),
            NullIfWhiteSpace(configuration["EMAIL_SMTP_ENABLE_SSL"])
        }.Any(value => value is not null);

        if (!int.TryParse(configuration["EMAIL_SMTP_PORT"], out var port))
        {
            if (NullIfWhiteSpace(configuration["EMAIL_SMTP_PORT"]) is not null)
            {
                throw new InvalidOperationException("EMAIL_SMTP_PORT must be a valid TCP port.");
            }

            port = 587;
        }

        var sslValue = NullIfWhiteSpace(configuration["EMAIL_SMTP_ENABLE_SSL"]);
        var enableSsl = true;
        if (sslValue is not null && !bool.TryParse(sslValue, out enableSsl))
        {
            throw new InvalidOperationException("EMAIL_SMTP_ENABLE_SSL must be true or false.");
        }

        Uri? frontendBaseUri = null;
        if (frontendUrl is not null
            && (!Uri.TryCreate(frontendUrl, UriKind.Absolute, out frontendBaseUri)
                || (frontendBaseUri.Scheme != Uri.UriSchemeHttp
                    && frontendBaseUri.Scheme != Uri.UriSchemeHttps)))
        {
            throw new InvalidOperationException("FRONTEND_BASE_URL must be an absolute HTTP or HTTPS URL.");
        }

        if (fromAddress is not null)
        {
            try { _ = new MailAddress(fromAddress); }
            catch (FormatException exception) { throw new InvalidOperationException("EMAIL_FROM_ADDRESS must be a valid email address.", exception); }
        }

        if ((username is null) != (password is null))
        {
            throw new InvalidOperationException("EMAIL_SMTP_USERNAME and EMAIL_SMTP_PASSWORD must both be configured when SMTP authentication is used.");
        }

        if (logVerificationCode && !isDevelopment)
        {
            throw new InvalidOperationException("EMAIL_LOG_VERIFICATION_CODE can only be enabled in Development.");
        }

        var options = new EmailDeliveryOptions(
            host,
            port,
            username,
            password,
            enableSsl,
            fromAddress,
            fromName,
            frontendBaseUri,
            logVerificationCode);
        if (hasEmailSettings && (!options.IsConfigured || port is < 1 or > 65535))
        {
            throw new InvalidOperationException("Email configuration requires EMAIL_SMTP_HOST, EMAIL_FROM_ADDRESS, and FRONTEND_BASE_URL, with a valid SMTP port.");
        }

        return options;
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
