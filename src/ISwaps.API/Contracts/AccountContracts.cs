using System.ComponentModel.DataAnnotations;

namespace ISwaps.API.Contracts;

/// <summary>Request to register a marketplace account.</summary>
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

/// <summary>Credentials used to sign in.</summary>
public sealed record LoginRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(128)]
    public required string Password { get; init; }
}

/// <summary>Refresh token used to rotate an authentication session.</summary>
public sealed record RefreshRequest
{
    [Required, MaxLength(512)]
    public required string RefreshToken { get; init; }
}

/// <summary>Token used to confirm an email address.</summary>
public sealed record VerifyEmailRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(2048)]
    public required string Token { get; init; }
}

/// <summary>Email address used to request verification delivery.</summary>
public sealed record EmailAddressRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }
}

/// <summary>Payload to reset an account password.</summary>
public sealed record ResetPasswordRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(2048)]
    public required string Token { get; init; }

    [Required, MinLength(12), MaxLength(128)]
    public required string NewPassword { get; init; }
}

/// <summary>Updates the signed-in user's profile fields.</summary>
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

/// <summary>Authentication tokens returned to a signed-in client.</summary>
public sealed record AuthTokensResponse(
    Guid UserId,
    string Email,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);

/// <summary>Information returned after account registration.</summary>
public sealed record RegistrationResponse(Guid UserId, string Email, bool EmailVerificationRequired);

/// <summary>Private profile data for the signed-in account owner.</summary>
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

/// <summary>Privacy-safe public profile data.</summary>
public sealed record PublicProfileResponse(
    Guid Id,
    string DisplayName,
    string? ProfileImageUrl,
    string? State,
    string? City,
    DateTimeOffset CreatedAt);

/// <summary>Generic response that does not reveal account existence.</summary>
public sealed record AcceptedResponse(string Message);
