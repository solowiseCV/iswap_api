namespace ISwaps.Application.Abstractions.Accounts;

public interface IAccountService
{
    Task<AccountOperationResult<RegisteredAccount>> RegisterAsync(
        string email,
        string displayName,
        string password,
        string? phoneNumber,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<AuthenticatedAccount>> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<AuthenticatedAccount>> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<bool>> LogoutAsync(
        string refreshToken,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<bool>> VerifyEmailAsync(
        string email,
        string token,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<bool>> ResendEmailVerificationAsync(
        string email,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<bool>> ForgotPasswordAsync(
        string email,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<bool>> ResetPasswordAsync(
        string email,
        string token,
        string newPassword,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<CurrentUserProfile>> GetCurrentProfileAsync(
        Guid userId,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<CurrentUserProfile>> UpdateCurrentProfileAsync(
        Guid userId,
        string displayName,
        string? profileImageUrl,
        string? state,
        string? city,
        string? phoneNumber,
        CancellationToken cancellationToken);

    Task<AccountOperationResult<PublicUserProfile>> GetPublicProfileAsync(
        Guid userId,
        CancellationToken cancellationToken);
}
