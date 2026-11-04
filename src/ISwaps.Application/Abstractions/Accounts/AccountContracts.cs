namespace ISwaps.Application.Abstractions.Accounts;

public enum AccountOperationStatus
{
    Succeeded,
    InvalidInput,
    InvalidCredentials,
    EmailNotConfirmed,
    AlreadyExists,
    InvalidToken,
    Disabled,
    NotFound,
    Conflict
}

public sealed record AccountError(string Code, string Description);

public sealed record RegisteredAccount(Guid UserId, string Email);

public sealed record AuthenticatedAccount(
    Guid UserId,
    string Email,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);

public sealed record CurrentUserProfile(
    Guid Id,
    string Email,
    string DisplayName,
    string? ProfileImageUrl,
    string? State,
    string? City,
    string? PhoneNumber,
    bool EmailConfirmed,
    DateTimeOffset CreatedAt);

public sealed record PublicUserProfile(
    Guid Id,
    string DisplayName,
    string? ProfileImageUrl,
    string? State,
    string? City,
    DateTimeOffset CreatedAt);

public sealed record AccountOperationResult<T>(
    AccountOperationStatus Status,
    T? Value = default,
    IReadOnlyList<AccountError>? Errors = null)
{
    public static AccountOperationResult<T> Success(T value) =>
        new(AccountOperationStatus.Succeeded, value);

    public static AccountOperationResult<T> Failure(
        AccountOperationStatus status,
        IReadOnlyList<AccountError>? errors = null) =>
        new(status, Errors: errors);
}
