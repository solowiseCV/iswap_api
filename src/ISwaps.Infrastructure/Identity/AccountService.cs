using System.Security.Cryptography;
using System.Text;
using ISwaps.Application.Abstractions.Accounts;
using ISwaps.Domain.Entities;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ISwaps.Infrastructure.Identity;

public sealed partial class AccountService(
    UserManager<ApplicationUser> userManager,
    AppDbContext dbContext,
    JwtTokenService tokenService,
    IEmailSender emailSender) : IAccountService
{
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly AppDbContext _dbContext = dbContext;
    private readonly JwtTokenService _tokenService = tokenService;
    private readonly IEmailSender _emailSender = emailSender;

    public async Task<AccountOperationResult<RegisteredAccount>> RegisterAsync(
        string email,
        string displayName,
        string password,
        string? phoneNumber,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = email.Trim();
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var user = new ApplicationUser
        {
            Email = normalizedEmail,
            UserName = normalizedEmail,
            PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim(),
            PhoneNumberConfirmed = false,
            EmailConfirmed = false,
            IsDisabled = false
        };

        var creation = await _userManager.CreateAsync(user, password);
        if (!creation.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            var errors = ToErrors(creation.Errors);
            if (errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                return AccountOperationResult<RegisteredAccount>.Failure(AccountOperationStatus.AlreadyExists);
            }

            return AccountOperationResult<RegisteredAccount>.Failure(
                AccountOperationStatus.InvalidInput,
                errors);
        }

        _dbContext.UserProfiles.Add(new UserProfile(user.Id, displayName));
        await _dbContext.SaveChangesAsync(cancellationToken);
        await SendEmailVerificationAsync(user, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return AccountOperationResult<RegisteredAccount>.Success(
            new RegisteredAccount(user.Id, normalizedEmail));
    }

    public async Task<AccountOperationResult<AuthenticatedAccount>> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null || await _userManager.IsLockedOutAsync(user))
        {
            return AccountOperationResult<AuthenticatedAccount>.Failure(
                AccountOperationStatus.InvalidCredentials);
        }

        if (!await _userManager.CheckPasswordAsync(user, password))
        {
            await _userManager.AccessFailedAsync(user);
            return AccountOperationResult<AuthenticatedAccount>.Failure(
                AccountOperationStatus.InvalidCredentials);
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        if (user.IsDisabled)
        {
            return AccountOperationResult<AuthenticatedAccount>.Failure(AccountOperationStatus.Disabled);
        }

        if (!user.EmailConfirmed)
        {
            return AccountOperationResult<AuthenticatedAccount>.Failure(
                AccountOperationStatus.EmailNotConfirmed);
        }

        var token = await CreateSessionAsync(user, Guid.NewGuid(), cancellationToken);
        return AccountOperationResult<AuthenticatedAccount>.Success(token);
    }

    public async Task<AccountOperationResult<AuthenticatedAccount>> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return AccountOperationResult<AuthenticatedAccount>.Failure(AccountOperationStatus.InvalidToken);
        }

        var tokenHash = JwtTokenService.HashRefreshToken(refreshToken);
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var storedToken = await _dbContext.RefreshTokens
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

        if (storedToken is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AccountOperationResult<AuthenticatedAccount>.Failure(AccountOperationStatus.InvalidToken);
        }

        if (storedToken.RevokedAt is not null)
        {
            await RevokeFamilyAsync(storedToken.FamilyId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return AccountOperationResult<AuthenticatedAccount>.Failure(AccountOperationStatus.InvalidToken);
        }

        var now = DateTimeOffset.UtcNow;
        if (storedToken.ExpiresAt <= now)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AccountOperationResult<AuthenticatedAccount>.Failure(AccountOperationStatus.InvalidToken);
        }

        var user = await _userManager.FindByIdAsync(storedToken.UserId.ToString());
        if (user is null || user.IsDisabled || !user.EmailConfirmed)
        {
            await RevokeFamilyAsync(storedToken.FamilyId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return AccountOperationResult<AuthenticatedAccount>.Failure(AccountOperationStatus.InvalidToken);
        }

        var replacement = _tokenService.CreateRefreshToken();
        storedToken.Revoke(now, replacement.Hash);
        _dbContext.RefreshTokens.Add(new RefreshToken(
            user.Id,
            storedToken.FamilyId,
            replacement.Hash,
            now,
            replacement.ExpiresAt));

        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            await RevokeFamilyAsync(storedToken.FamilyId, cancellationToken);
            return AccountOperationResult<AuthenticatedAccount>.Failure(AccountOperationStatus.InvalidToken);
        }

        var roles = await _userManager.GetRolesAsync(user);
        var accessToken = _tokenService.CreateAccessToken(user, roles);
        return AccountOperationResult<AuthenticatedAccount>.Success(new AuthenticatedAccount(
            user.Id,
            user.Email!,
            accessToken.Token,
            accessToken.ExpiresAt,
            replacement.Token,
            replacement.ExpiresAt));
    }

    public async Task<AccountOperationResult<bool>> LogoutAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return AccountOperationResult<bool>.Success(true);
        }

        var tokenHash = JwtTokenService.HashRefreshToken(refreshToken);
        var storedToken = await _dbContext.RefreshTokens
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

        if (storedToken is not null)
        {
            await RevokeFamilyAsync(storedToken.FamilyId, cancellationToken);
        }

        return AccountOperationResult<bool>.Success(true);
    }

    public async Task<AccountOperationResult<bool>> VerifyEmailAsync(
        string email,
        string token,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null || user.IsDisabled || string.IsNullOrWhiteSpace(token))
        {
            return AccountOperationResult<bool>.Failure(AccountOperationStatus.InvalidToken);
        }

        var result = await _userManager.ConfirmEmailAsync(user, DecodeToken(token));
        return result.Succeeded
            ? AccountOperationResult<bool>.Success(true)
            : AccountOperationResult<bool>.Failure(AccountOperationStatus.InvalidToken, ToErrors(result.Errors));
    }

    public async Task<AccountOperationResult<bool>> ResendEmailVerificationAsync(
        string email,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is not null && !user.EmailConfirmed && !user.IsDisabled)
        {
            await SendEmailVerificationAsync(user, cancellationToken);
        }

        return AccountOperationResult<bool>.Success(true);
    }

    public async Task<AccountOperationResult<bool>> ForgotPasswordAsync(
        string email,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is not null && user.EmailConfirmed && !user.IsDisabled)
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            await _emailSender.SendPasswordResetAsync(
                user.Email!,
                await GetDisplayNameAsync(user.Id, cancellationToken),
                EncodeToken(token),
                cancellationToken);
        }

        return AccountOperationResult<bool>.Success(true);
    }

    public async Task<AccountOperationResult<bool>> ResetPasswordAsync(
        string email,
        string token,
        string newPassword,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByEmailAsync(email.Trim());
        if (user is null || user.IsDisabled || string.IsNullOrWhiteSpace(token))
        {
            return AccountOperationResult<bool>.Failure(AccountOperationStatus.InvalidToken);
        }

        var result = await _userManager.ResetPasswordAsync(user, DecodeToken(token), newPassword);
        return result.Succeeded
            ? AccountOperationResult<bool>.Success(true)
            : AccountOperationResult<bool>.Failure(AccountOperationStatus.InvalidInput, ToErrors(result.Errors));
    }

    private async Task SendEmailVerificationAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        await _emailSender.SendEmailVerificationAsync(
            user.Email!,
            await GetDisplayNameAsync(user.Id, cancellationToken),
            EncodeToken(token),
            cancellationToken);
    }

    private Task<string> GetDisplayNameAsync(Guid userId, CancellationToken cancellationToken) =>
        _dbContext.UserProfiles
            .Where(profile => profile.Id == userId)
            .Select(profile => profile.DisplayName)
            .SingleAsync(cancellationToken);

    private async Task<AuthenticatedAccount> CreateSessionAsync(
        ApplicationUser user,
        Guid familyId,
        CancellationToken cancellationToken)
    {
        var roles = await _userManager.GetRolesAsync(user);
        var accessToken = _tokenService.CreateAccessToken(user, roles);
        var refreshToken = _tokenService.CreateRefreshToken();
        _dbContext.RefreshTokens.Add(new RefreshToken(
            user.Id,
            familyId,
            refreshToken.Hash,
            DateTimeOffset.UtcNow,
            refreshToken.ExpiresAt));
        await _dbContext.SaveChangesAsync(cancellationToken);

        return new AuthenticatedAccount(
            user.Id,
            user.Email!,
            accessToken.Token,
            accessToken.ExpiresAt,
            refreshToken.Token,
            refreshToken.ExpiresAt);
    }

    private async Task RevokeFamilyAsync(Guid familyId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await _dbContext.RefreshTokens
            .Where(token => token.FamilyId == familyId && token.RevokedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(token => token.RevokedAt, now)
                    .SetProperty(token => token.Version, token => token.Version + 1),
                cancellationToken);
    }

    private static IReadOnlyList<AccountError> ToErrors(IEnumerable<IdentityError> errors) =>
        errors.Select(error => new AccountError(error.Code, error.Description)).ToArray();

    private static string EncodeToken(string token) =>
        Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string DecodeToken(string token)
    {
        try
        {
            return Encoding.UTF8.GetString(Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return string.Empty;
        }
    }
}
