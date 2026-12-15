using System.ComponentModel.DataAnnotations;

namespace ISwaps.API.Contracts;

public sealed record RegisterRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public required string DisplayName { get; init; }

    [Required, MinLength(12), MaxLength(128)]
    public required string Password { get; init; }

    [MaxLength(32)]
    public string? PhoneNumber { get; init; }
}


public sealed record LoginRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(128)]
    public required string Password { get; init; }
}


public sealed record RefreshRequest
{
    [Required, MaxLength(512)]
    public required string RefreshToken { get; init; }
}


public sealed record VerifyEmailRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, StringLength(6, MinimumLength = 6), RegularExpression(@"^[0-9]{6}$")]
    public required string Code { get; init; }
}

public sealed record EmailAddressRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }
}

public sealed record ResetPasswordRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(2048)]
    public required string Token { get; init; }

    [Required, MinLength(12), MaxLength(128)]
    public required string NewPassword { get; init; }
}

public sealed record UpdateProfileRequest
{
    [Required, MinLength(1), MaxLength(100)]
    public required string DisplayName { get; init; }

    [MaxLength(2048)]
    public string? ProfileImageUrl { get; init; }

    [MaxLength(100)]
    public string? State { get; init; }

    [MaxLength(100)]
    public string? City { get; init; }

    [MaxLength(32)]
    public string? PhoneNumber { get; init; }
}
public sealed record AuthTokensResponse(
    Guid UserId,
    string Email,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);


public sealed record RegistrationResponse(Guid UserId, string Email, bool EmailVerificationRequired);
public sealed record CurrentProfileResponse(
    Guid Id,
    string Email,
    string DisplayName,
    string? ProfileImageUrl,
    string? State,
    string? City,
    string? PhoneNumber,
    bool EmailConfirmed,
    DateTimeOffset CreatedAt);


public sealed record PublicProfileResponse(
    Guid Id,
    string DisplayName,
    string? ProfileImageUrl,
    string? State,
    string? City,
    DateTimeOffset CreatedAt);
public sealed record AcceptedResponse(string Message);
