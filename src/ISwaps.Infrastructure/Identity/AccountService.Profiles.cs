using ISwaps.Application.Abstractions.Accounts;
using Microsoft.EntityFrameworkCore;

namespace ISwaps.Infrastructure.Identity;

public sealed partial class AccountService
{
    public async Task<AccountOperationResult<CurrentUserProfile>> GetCurrentProfileAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        var profile = await _dbContext.UserProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);

        if (user is null || user.IsDisabled || profile is null)
        {
            return AccountOperationResult<CurrentUserProfile>.Failure(AccountOperationStatus.NotFound);
        }

        return AccountOperationResult<CurrentUserProfile>.Success(new CurrentUserProfile(
            user.Id,
            user.Email!,
            profile.DisplayName,
            profile.ProfileImageUrl,
            profile.State,
            profile.City,
            user.PhoneNumber,
            user.EmailConfirmed,
            profile.CreatedAt));
    }

    public async Task<AccountOperationResult<CurrentUserProfile>> UpdateCurrentProfileAsync(
        Guid userId,
        string displayName,
        string? profileImageUrl,
        string? state,
        string? city,
        string? phoneNumber,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        var profile = await _dbContext.UserProfiles
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);

        if (user is null || user.IsDisabled || profile is null)
        {
            return AccountOperationResult<CurrentUserProfile>.Failure(AccountOperationStatus.NotFound);
        }

        if (!string.IsNullOrWhiteSpace(profileImageUrl)
            && (!Uri.TryCreate(profileImageUrl, UriKind.Absolute, out var imageUri)
                || imageUri.Scheme is not ("http" or "https")))
        {
            return AccountOperationResult<CurrentUserProfile>.Failure(
                AccountOperationStatus.InvalidInput,
                [new AccountError("InvalidProfileImageUrl", "Profile image URL must be an absolute HTTP or HTTPS URL.")]);
        }

        if (phoneNumber?.Length > 32)
        {
            return AccountOperationResult<CurrentUserProfile>.Failure(
                AccountOperationStatus.InvalidInput,
                [new AccountError("InvalidPhoneNumber", "Phone number cannot exceed 32 characters.")]);
        }

        try
        {
            profile.Update(displayName, profileImageUrl, state, city);
        }
        catch (ArgumentException exception)
        {
            return AccountOperationResult<CurrentUserProfile>.Failure(
                AccountOperationStatus.InvalidInput,
                [new AccountError("InvalidProfile", exception.Message)]);
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var phoneUpdate = await _userManager.SetPhoneNumberAsync(user, string.IsNullOrWhiteSpace(phoneNumber)
            ? null
            : phoneNumber.Trim());
        if (!phoneUpdate.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AccountOperationResult<CurrentUserProfile>.Failure(
                AccountOperationStatus.InvalidInput,
                phoneUpdate.Errors.Select(error => new AccountError(error.Code, error.Description)).ToArray());
        }

        user.PhoneNumberConfirmed = false;
        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetCurrentProfileAsync(userId, cancellationToken);
    }

    public async Task<AccountOperationResult<PublicUserProfile>> GetPublicProfileAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDisabled)
        {
            return AccountOperationResult<PublicUserProfile>.Failure(AccountOperationStatus.NotFound);
        }

        var profile = await _dbContext.UserProfiles
            .AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new PublicUserProfile(
                candidate.Id,
                candidate.DisplayName,
                candidate.ProfileImageUrl,
                candidate.State,
                candidate.City,
                candidate.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);

        return profile is null
            ? AccountOperationResult<PublicUserProfile>.Failure(AccountOperationStatus.NotFound)
            : AccountOperationResult<PublicUserProfile>.Success(profile);
    }
}
