namespace ISwaps.Infrastructure.Identity;

public sealed class JwtSettings
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Issuer)
            || string.IsNullOrWhiteSpace(Audience)
            || string.IsNullOrWhiteSpace(SigningKey)
            || System.Text.Encoding.UTF8.GetByteCount(SigningKey) < 32)
        {
            throw new InvalidOperationException(
                "JWT issuer, audience, and a signing key of at least 32 bytes must be configured.");
        }

        if (SigningKey.StartsWith("very_long_jwt_signing_key_", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The JWT signing key is still a placeholder.");
        }

        if (AccessTokenMinutes is < 1 or > 60 || RefreshTokenDays is < 1 or > 90)
        {
            throw new InvalidOperationException("JWT access/refresh token lifetimes are outside allowed bounds.");
        }
    }
}
