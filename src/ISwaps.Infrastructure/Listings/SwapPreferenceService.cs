using ISwaps.Application.Abstractions.Listings;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ISwaps.Infrastructure.Listings;

public sealed class SwapPreferenceService(AppDbContext dbContext) : ISwapPreferenceService
{
    private const int MaximumPreferencesPerListing = 20;
    private readonly AppDbContext _dbContext = dbContext;

    public async Task<ListingResult<ListingPreferenceItem>> AddAsync(
        Guid ownerId,
        Guid listingId,
        ListingPreferenceInput input,
        CancellationToken cancellationToken)
    {
        var listing = await _dbContext.Listings
            .Include(candidate => candidate.SwapPreferences)
            .SingleOrDefaultAsync(
                candidate => candidate.Id == listingId && candidate.OwnerId == ownerId,
                cancellationToken);
        if (listing is null)
        {
            return ListingResult<ListingPreferenceItem>.Failure(ListingOperationStatus.NotFound);
        }

        var canEdit = ValidateListingCanEdit(listing);
        if (canEdit is not null)
        {
            return canEdit;
        }

        var inputValidation = await ValidateInputAsync(input, cancellationToken);
        if (inputValidation is not null)
        {
            return inputValidation;
        }

        if (listing.SwapPreferences.Count >= MaximumPreferencesPerListing)
        {
            return Failure<ListingPreferenceItem>(
                ListingOperationStatus.Conflict,
                "PreferenceLimit",
                $"A listing may have at most {MaximumPreferencesPerListing} swap preferences.");
        }

        try
        {
            var preference = CreatePreference(listing.Id, input);
            listing.SwapPreferences.Add(preference);
            _dbContext.SwapPreferences.Add(preference);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return ListingResult<ListingPreferenceItem>.Success(ToItem(preference));
        }
        catch (ArgumentException exception)
        {
            return Failure<ListingPreferenceItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidSwapPreference",
                exception.Message);
        }
    }

    public async Task<ListingResult<ListingPreferenceItem>> UpdateAsync(
        Guid ownerId,
        Guid preferenceId,
        ListingPreferenceInput input,
        CancellationToken cancellationToken)
    {
        var preference = await _dbContext.SwapPreferences
            .SingleOrDefaultAsync(
                candidate => candidate.Id == preferenceId
                    && _dbContext.Listings.Any(listing =>
                        listing.Id == candidate.ListingId && listing.OwnerId == ownerId),
                cancellationToken);
        if (preference is null)
        {
            return ListingResult<ListingPreferenceItem>.Failure(ListingOperationStatus.NotFound);
        }

        var listing = await _dbContext.Listings
            .SingleAsync(candidate => candidate.Id == preference.ListingId, cancellationToken);
        var canEdit = ValidateListingCanEdit(listing);
        if (canEdit is not null)
        {
            return canEdit;
        }

        var inputValidation = await ValidateInputAsync(input, cancellationToken);
        if (inputValidation is not null)
        {
            return inputValidation;
        }

        try
        {
            preference.Update(
                input.DesiredBrandId,
                input.DesiredModelId,
                input.StoragePreference,
                input.MinimumCondition,
                input.MaximumAmountOwnerWillAddKobo,
                input.AmountOwnerExpectsToReceiveKobo,
                input.Notes);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return ListingResult<ListingPreferenceItem>.Success(ToItem(preference));
        }
        catch (ArgumentException exception)
        {
            return Failure<ListingPreferenceItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidSwapPreference",
                exception.Message);
        }
    }

    public async Task<ListingResult<bool>> DeleteAsync(
        Guid ownerId,
        Guid preferenceId,
        CancellationToken cancellationToken)
    {
        var preference = await _dbContext.SwapPreferences
            .SingleOrDefaultAsync(
                candidate => candidate.Id == preferenceId
                    && _dbContext.Listings.Any(listing =>
                        listing.Id == candidate.ListingId && listing.OwnerId == ownerId),
                cancellationToken);
        if (preference is null)
        {
            return ListingResult<bool>.Failure(ListingOperationStatus.NotFound);
        }

        var listing = await _dbContext.Listings
            .SingleAsync(candidate => candidate.Id == preference.ListingId, cancellationToken);
        var canEdit = ValidateListingCanEdit(listing);
        if (canEdit is not null)
        {
            return ListingResult<bool>.Failure(canEdit.Status, canEdit.Errors);
        }

        if (listing.Intent == ListingIntent.SwapOnly
            && listing.Status == ListingStatus.Active
            && await _dbContext.SwapPreferences.CountAsync(
                candidate => candidate.ListingId == listing.Id,
                cancellationToken) == 1)
        {
            return Failure<bool>(
                ListingOperationStatus.Conflict,
                "SwapPreferenceRequired",
                "An active swap-only listing must retain at least one swap preference.");
        }

        _dbContext.SwapPreferences.Remove(preference);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return ListingResult<bool>.Success(true);
    }

    private async Task<ListingResult<ListingPreferenceItem>?> ValidateInputAsync(
        ListingPreferenceInput input,
        CancellationToken cancellationToken)
    {
        if (input.DesiredBrandId is null && input.DesiredModelId is null
            || input.MaximumAmountOwnerWillAddKobo < 0
            || input.AmountOwnerExpectsToReceiveKobo < 0
            || input.MinimumCondition.HasValue && !Enum.IsDefined(input.MinimumCondition.Value))
        {
            return Failure<ListingPreferenceItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidSwapPreference",
                "A preference requires a desired brand or model and valid non-negative terms.");
        }

        if (!string.IsNullOrWhiteSpace(input.StoragePreference)
            && input.StoragePreference.Trim().Length > 50
            || input.Notes?.Trim().Length > 1000)
        {
            return Failure<ListingPreferenceItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidSwapPreference",
                "Storage preferences cannot exceed 50 characters and notes cannot exceed 1000 characters.");
        }

        if (input.DesiredBrandId.HasValue)
        {
            var brandExists = await _dbContext.DeviceBrands.AnyAsync(
                brand => brand.Id == input.DesiredBrandId.Value && brand.IsActive,
                cancellationToken);
            if (!brandExists)
            {
                return ListingResult<ListingPreferenceItem>.Failure(ListingOperationStatus.NotFound);
            }
        }

        if (input.DesiredModelId.HasValue)
        {
            var modelBrandId = await (from model in _dbContext.DeviceModels
                                      join brand in _dbContext.DeviceBrands
                                          on model.BrandId equals brand.Id
                                      where model.Id == input.DesiredModelId.Value && brand.IsActive
                                      select (Guid?)model.BrandId)
                .SingleOrDefaultAsync(cancellationToken);
            if (!modelBrandId.HasValue)
            {
                return ListingResult<ListingPreferenceItem>.Failure(ListingOperationStatus.NotFound);
            }

            if (input.DesiredBrandId.HasValue && input.DesiredBrandId.Value != modelBrandId.Value)
            {
                return Failure<ListingPreferenceItem>(
                    ListingOperationStatus.InvalidInput,
                    "PreferenceBrandModelMismatch",
                    "The desired model must belong to the desired brand.");
            }
        }

        return null;
    }

    private static ListingResult<ListingPreferenceItem>? ValidateListingCanEdit(Listing listing)
    {
        if (listing.Intent == ListingIntent.SellOnly)
        {
            return Failure<ListingPreferenceItem>(
                ListingOperationStatus.Conflict,
                "SellOnlyHasNoPreferences",
                "Sell-only listings cannot have swap preferences.");
        }

        if (listing.Status is ListingStatus.Sold or ListingStatus.Swapped
            or ListingStatus.Removed or ListingStatus.Suspended)
        {
            return Failure<ListingPreferenceItem>(
                ListingOperationStatus.Conflict,
                "ListingNotEditable",
                "A sold, swapped, removed, or suspended listing cannot be edited.");
        }

        return null;
    }

    private static SwapPreference CreatePreference(Guid listingId, ListingPreferenceInput input) =>
        new(
            listingId,
            input.DesiredBrandId,
            input.DesiredModelId,
            input.StoragePreference,
            input.MinimumCondition,
            input.MaximumAmountOwnerWillAddKobo,
            input.AmountOwnerExpectsToReceiveKobo,
            input.Notes);

    private static ListingPreferenceItem ToItem(SwapPreference preference) =>
        new(
            preference.Id,
            preference.DesiredBrandId,
            preference.DesiredModelId,
            preference.StoragePreference,
            preference.MinimumCondition,
            preference.MaximumAmountOwnerWillAddKobo,
            preference.AmountOwnerExpectsToReceiveKobo,
            preference.Notes);

    private static ListingResult<T> Failure<T>(
        ListingOperationStatus status,
        string code,
        string description) =>
        ListingResult<T>.Failure(status, [new ListingError(code, description)]);
}
