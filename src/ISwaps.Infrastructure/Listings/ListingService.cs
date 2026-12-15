using ISwaps.Application.Abstractions.Listings;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ISwaps.Infrastructure.Listings;

public sealed class ListingService( AppDbContext dbContext, UserManager<ApplicationUser> userManager, IListingImageStorage imageStorage) : IListingService
{
    private const int MaximumActiveListings = 3;
    private const int MaximumImagesPerListing = 8;
    private const int MaximumPreferencesPerListing = 20;
    private readonly AppDbContext _dbContext = dbContext;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly IListingImageStorage _imageStorage = imageStorage;

    public async Task<ListingResult<ListingItem>> CreateAsync(
        Guid ownerId,
        Guid deviceModelId,
        ListingIntent intent,
        DeviceCondition condition,
        string? storage,
        string? colour,
        NetworkStatus networkStatus,
        int? batteryHealthPercentage,
        long? askingPriceKobo,
        string description,
        string state,
        string city,
        ListingConditionDisclosure? conditionDisclosure,
        IReadOnlyList<ListingPreferenceInput> swapPreferences,
        CancellationToken cancellationToken) {
        var user = await _userManager.FindByIdAsync(ownerId.ToString());
        if (user is null || user.IsDisabled || !user.EmailConfirmed)
        {
            return Failure<ListingItem>(ListingOperationStatus.Forbidden,"AccountNotEligible", "An enabled account with a confirmed email is required to create listings.");
        }

        var model = await _dbContext.DeviceModels.AsNoTracking().Where(candidate => candidate.Id == deviceModelId)
            .Join(
                _dbContext.DeviceBrands.AsNoTracking().Where(brand => brand.IsActive),
                candidate => candidate.BrandId,
                brand => brand.Id,
                (candidate, _) => candidate)
            .SingleOrDefaultAsync(cancellationToken);
        if (model is null)
        {
            return ListingResult<ListingItem>.Failure(ListingOperationStatus.NotFound);
        }

        var validation = await ValidateListingContentAsync(
            intent, condition, networkStatus, askingPriceKobo, conditionDisclosure,
            swapPreferences, false, cancellationToken);
        if (validation is not null)
        {
            return validation;
        }

        Listing listing;
        try
        {
            listing = new Listing(
                ownerId,
                deviceModelId,
                intent,
                condition,
                storage,
                colour,
                networkStatus,
                batteryHealthPercentage,
                askingPriceKobo,
                description,
                state,
                city,
                conditionDisclosure);
        }
        catch (ArgumentException exception)
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidListing",
                exception.Message);
        }

        AddPreferences(listing, swapPreferences);
        _dbContext.Listings.Add(listing);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return ListingResult<ListingItem>.Success((await ToItemsAsync([listing], cancellationToken))[0]);
    }

    public async Task<ListingResult<ListingItem>> GetAsync(
        Guid listingId,
        Guid? viewerId,
        CancellationToken cancellationToken)
    {
        var listing = await QueryListings().SingleOrDefaultAsync(candidate => candidate.Id == listingId, cancellationToken);
        if (listing is null)
        {
            return ListingResult<ListingItem>.Failure(ListingOperationStatus.NotFound);
        }

        var isOwner = viewerId.HasValue && listing.OwnerId == viewerId.Value;
        if (!isOwner
            && (listing.Status != ListingStatus.Active
                || listing.ExpiresAt is null
                || listing.ExpiresAt <= DateTimeOffset.UtcNow))
        {
            return ListingResult<ListingItem>.Failure(ListingOperationStatus.NotFound);
        }

        return ListingResult<ListingItem>.Success((await ToItemsAsync([listing], cancellationToken))[0]);
    }

    public async Task<ListingResult<ListingPage<ListingItem>>> GetPublicListingsAsync(
        string? search,
        string? state,
        string? city,
        Guid? brandId,
        Guid? modelId,
        ListingIntent? intent,
        DeviceCondition? condition,
        string? storage,
        long? minimumPriceKobo,
        long? maximumPriceKobo,
        bool? swapAvailable,
        ListingSortOrder sortOrder,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return InvalidPage<ListingPage<ListingItem>>();
        }

        if ((intent.HasValue && !Enum.IsDefined(intent.Value))
            || (condition.HasValue && !Enum.IsDefined(condition.Value))
            || !Enum.IsDefined(sortOrder)
            || (minimumPriceKobo.HasValue && maximumPriceKobo.HasValue
                && minimumPriceKobo.Value > maximumPriceKobo.Value))
        {
            return Failure<ListingPage<ListingItem>>(
                ListingOperationStatus.InvalidInput,
                "InvalidSearchFilter",
                "Search filters must contain supported values and a valid price range.");
        }

        var now = DateTimeOffset.UtcNow;
        var query = from listing in QueryListings()
                    join model in _dbContext.DeviceModels.AsNoTracking() on listing.DeviceModelId equals model.Id
                    join brand in _dbContext.DeviceBrands.AsNoTracking() on model.BrandId equals brand.Id
                    where listing.Status == ListingStatus.Active
                        && listing.ExpiresAt != null
                        && listing.ExpiresAt > now
                        && brand.IsActive
                    select new { Listing = listing, Model = model, Brand = brand };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(item =>
                item.Listing.Description.ToLower().Contains(term)
                || item.Model.Name.ToLower().Contains(term)
                || item.Brand.Name.ToLower().Contains(term)
                || item.Listing.Storage!.ToLower().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(state))
        {
            var stateTerm = state.Trim().ToLowerInvariant();
            query = query.Where(item => item.Listing.State.ToLower() == stateTerm);
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            var cityTerm = city.Trim().ToLowerInvariant();
            query = query.Where(item => item.Listing.City.ToLower() == cityTerm);
        }

        if (brandId.HasValue)
        {
            query = query.Where(item => item.Model.BrandId == brandId.Value);
        }

        if (modelId.HasValue)
        {
            query = query.Where(item => item.Model.Id == modelId.Value);
        }

        if (intent.HasValue)
        {
            query = query.Where(item => item.Listing.Intent == intent.Value);
        }

        if (condition.HasValue)
        {
            query = query.Where(item => item.Listing.Condition == condition.Value);
        }

        if (!string.IsNullOrWhiteSpace(storage))
        {
            var storageTerm = storage.Trim().ToLowerInvariant();
            query = query.Where(item => item.Listing.Storage != null
                && item.Listing.Storage.ToLower() == storageTerm);
        }

        if (minimumPriceKobo.HasValue)
        {
            query = query.Where(item => item.Listing.AskingPriceKobo >= minimumPriceKobo.Value);
        }

        if (maximumPriceKobo.HasValue)
        {
            query = query.Where(item => item.Listing.AskingPriceKobo <= maximumPriceKobo.Value);
        }

        if (swapAvailable.HasValue)
        {
            query = query.Where(item => swapAvailable.Value
                ? item.Listing.Intent != ListingIntent.SellOnly
                : item.Listing.Intent == ListingIntent.SellOnly);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var orderedQuery = sortOrder switch
        {
            ListingSortOrder.PriceAscending => query
                .OrderBy(item => item.Listing.AskingPriceKobo == null)
                .ThenBy(item => item.Listing.AskingPriceKobo)
                .ThenBy(item => item.Listing.Id),
            ListingSortOrder.PriceDescending => query
                .OrderBy(item => item.Listing.AskingPriceKobo == null)
                .ThenByDescending(item => item.Listing.AskingPriceKobo)
                .ThenBy(item => item.Listing.Id),
            _ => query
                .OrderByDescending(item => item.Listing.PublishedAt)
                .ThenBy(item => item.Listing.Id)
        };
        var listings = await orderedQuery
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .Select(item => item.Listing)
            .ToArrayAsync(cancellationToken);

        var items = await ToItemsAsync(listings, cancellationToken);
        return ListingResult<ListingPage<ListingItem>>.Success(
            new ListingPage<ListingItem>(items, page, pageSize, totalCount));
    }

    public async Task<ListingResult<bool>> SaveAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var isPublic = await (from listing in _dbContext.Listings.AsNoTracking()
                              join model in _dbContext.DeviceModels.AsNoTracking()
                                  on listing.DeviceModelId equals model.Id
                              join brand in _dbContext.DeviceBrands.AsNoTracking()
                                  on model.BrandId equals brand.Id
                              where listing.Id == listingId
                                  && listing.Status == ListingStatus.Active
                                  && listing.ExpiresAt != null
                                  && listing.ExpiresAt > now
                                  && brand.IsActive
                              select listing.Id).AnyAsync(cancellationToken);
        if (!isPublic)
        {
            return ListingResult<bool>.Failure(ListingOperationStatus.NotFound);
        }

        var alreadySaved = await _dbContext.SavedListings
            .AnyAsync(saved => saved.UserId == userId && saved.ListingId == listingId, cancellationToken);
        if (alreadySaved)
        {
            return ListingResult<bool>.Success(true);
        }

        var savedListing = new SavedListing(userId, listingId);
        _dbContext.SavedListings.Add(savedListing);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: "UX_SavedListings_UserId_ListingId"
            })
        {
            _dbContext.Entry(savedListing).State = EntityState.Detached;
        }

        return ListingResult<bool>.Success(true);
    }

    public async Task<ListingResult<bool>> UnsaveAsync(
        Guid userId,
        Guid listingId,
        CancellationToken cancellationToken)
    {
        var savedListing = await _dbContext.SavedListings
            .SingleOrDefaultAsync(
                saved => saved.UserId == userId && saved.ListingId == listingId,
                cancellationToken);
        if (savedListing is not null)
        {
            _dbContext.SavedListings.Remove(savedListing);
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return ListingResult<bool>.Success(true);
    }

    public async Task<ListingResult<ListingPage<ListingItem>>> GetSavedListingsAsync(Guid userId,int page, int pageSize, CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return InvalidPage<ListingPage<ListingItem>>();
        }

        var now = DateTimeOffset.UtcNow;
        var query = from saved in _dbContext.SavedListings.AsNoTracking()
                    join listing in _dbContext.Listings.AsNoTracking()
                        on saved.ListingId equals listing.Id
                    join model in _dbContext.DeviceModels.AsNoTracking()
                        on listing.DeviceModelId equals model.Id
                    join brand in _dbContext.DeviceBrands.AsNoTracking()
                        on model.BrandId equals brand.Id
                    where saved.UserId == userId
                        && listing.Status == ListingStatus.Active
                        && listing.ExpiresAt != null
                        && listing.ExpiresAt > now
                        && brand.IsActive
                    select new { Saved = saved, Listing = listing };

        var totalCount = await query.CountAsync(cancellationToken);
        var listingIds = await query
            .OrderByDescending(item => item.Saved.CreatedAt)
            .ThenBy(item => item.Saved.Id)
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .Select(item => item.Listing.Id)
            .ToArrayAsync(cancellationToken);
        var listingsById = await QueryListings()
            .Where(listing => listingIds.Contains(listing.Id))
            .ToDictionaryAsync(listing => listing.Id, cancellationToken);
        var orderedListings = listingIds.Select(listingId => listingsById[listingId]).ToArray();
        var items = await ToItemsAsync(orderedListings, cancellationToken);
        return ListingResult<ListingPage<ListingItem>>.Success(
            new ListingPage<ListingItem>(items, page, pageSize, totalCount));
    }

    public async Task<ListingResult<ListingPage<ListingItem>>> GetUserListingsAsync(
        Guid ownerId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return InvalidPage<ListingPage<ListingItem>>();
        }

        var query = QueryListings().Where(listing => listing.OwnerId == ownerId);
        var totalCount = await query.CountAsync(cancellationToken);
        var listings = await query
            .OrderByDescending(listing => listing.CreatedAt)
            .ThenBy(listing => listing.Id)
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .ToArrayAsync(cancellationToken);
        var items = await ToItemsAsync(listings, cancellationToken);
        return ListingResult<ListingPage<ListingItem>>.Success(
            new ListingPage<ListingItem>(items, page, pageSize, totalCount));
    }

    public async Task<ListingResult<ListingItem>> UpdateAsync(
        Guid ownerId,
        Guid listingId,
        Guid deviceModelId,
        ListingIntent intent,
        DeviceCondition condition,
        string? storage,
        string? colour,
        NetworkStatus networkStatus,
        int? batteryHealthPercentage,
        long? askingPriceKobo,
        string description,
        string state,
        string city,
        ListingConditionDisclosure? conditionDisclosure,
        IReadOnlyList<ListingPreferenceInput> swapPreferences,
        CancellationToken cancellationToken)
    {
        var listing = await QueryListings(tracking: true)
            .SingleOrDefaultAsync(candidate => candidate.Id == listingId && candidate.OwnerId == ownerId,
                cancellationToken);
        if (listing is null)
        {
            return ListingResult<ListingItem>.Failure(ListingOperationStatus.NotFound);
        }

        if (listing.Status is ListingStatus.Sold or ListingStatus.Swapped
            or ListingStatus.Removed or ListingStatus.Suspended)
        {
            return Failure<ListingItem>(
                ListingOperationStatus.Conflict,
                "ListingNotEditable",
                "A sold, swapped, removed, or suspended listing cannot be edited.");
        }

        var modelExists = await _dbContext.DeviceModels
            .AnyAsync(model => model.Id == deviceModelId
                && _dbContext.DeviceBrands.Any(brand => brand.Id == model.BrandId && brand.IsActive),
                cancellationToken);
        if (!modelExists)
        {
            return ListingResult<ListingItem>.Failure(ListingOperationStatus.NotFound);
        }

        var validation = await ValidateListingContentAsync(
            intent, condition, networkStatus, askingPriceKobo, conditionDisclosure,
            swapPreferences, false, cancellationToken);
        if (validation is not null)
        {
            return validation;
        }

        var activeSubscription = listing.Status == ListingStatus.Active
            ? await GetActiveSubscriptionAsync(ownerId, cancellationToken)
            : null;
        if (listing.Status == ListingStatus.Active && activeSubscription is null)
        {
            return Failure<ListingItem>(
                ListingOperationStatus.Conflict,
                "SubscriptionRequired",
                "Renew the subscription before editing an active listing.");
        }

        try
        {
            listing.Update(
                deviceModelId,
                intent,
                condition,
                storage,
                colour,
                networkStatus,
                batteryHealthPercentage,
                askingPriceKobo,
                description,
                state,
                city,
                conditionDisclosure);
        }
        catch (ArgumentException exception)
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidListing",
                exception.Message);
        }

        _dbContext.SwapPreferences.RemoveRange(listing.SwapPreferences);
        listing.SwapPreferences.Clear();
        AddPreferences(listing, swapPreferences);
        if (activeSubscription?.EndsAt is { } subscriptionEnd)
        {
            listing.SetExpiry(subscriptionEnd);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ListingResult<ListingItem>.Success((await ToItemsAsync([listing], cancellationToken))[0]);
    }

    public async Task<ListingResult<ListingItem>> ChangeStatusAsync(
        Guid ownerId,
        Guid listingId,
        ListingStatus status,
        CancellationToken cancellationToken)
    {
        var listing = await QueryListings(tracking: true)
            .SingleOrDefaultAsync(candidate => candidate.Id == listingId && candidate.OwnerId == ownerId,
                cancellationToken);
        if (listing is null)
        {
            return ListingResult<ListingItem>.Failure(ListingOperationStatus.NotFound);
        }

        if (listing.Status == status)
        {
            return ListingResult<ListingItem>.Success((await ToItemsAsync([listing], cancellationToken))[0]);
        }
        var previousStatus = listing.Status;

        if (status == ListingStatus.Active)
        {
            var validation = await ValidateListingContentAsync(
                listing.Intent,
                listing.Condition,
                listing.NetworkStatus,
                listing.AskingPriceKobo,
                listing.ConditionDisclosure,
                listing.SwapPreferences.Select(ToInput).ToArray(),
                true,
                cancellationToken);
            if (validation is not null)
            {
                return validation;
            }

            var subscription = await GetActiveSubscriptionAsync(ownerId, cancellationToken);
            if (subscription is null)
            {
                return Failure<ListingItem>(
                    ListingOperationStatus.Conflict,
                    "SubscriptionRequired",
                    "An active subscription is required to publish a listing.");
            }

            var activeCount = await _dbContext.Listings.CountAsync(
                candidate => candidate.OwnerId == ownerId
                    && candidate.Id != listingId
                    && candidate.Status == ListingStatus.Active
                    && candidate.ExpiresAt > DateTimeOffset.UtcNow,
                cancellationToken);
            if (activeCount >= MaximumActiveListings)
            {
                return Failure<ListingItem>(
                    ListingOperationStatus.Conflict,
                    "ActiveListingLimit",
                    $"A user may have at most {MaximumActiveListings} active listings.");
            }

            try
            {
                listing.ChangeStatus(ListingStatus.Active);
                listing.SetExpiry(subscription.EndsAt!.Value);
            }
            catch (InvalidOperationException exception)
            {
                return Failure<ListingItem>(
                    ListingOperationStatus.Conflict,
                    "InvalidStatusTransition",
                    exception.Message);
            }
            catch (ArgumentException exception)
            {
                return Failure<ListingItem>(
                    ListingOperationStatus.Conflict,
                    "InvalidSubscriptionExpiry",
                    exception.Message);
            }
        }
        else
        {
            try
            {
                listing.ChangeStatus(status);
            }
            catch (InvalidOperationException exception)
            {
                return Failure<ListingItem>(
                    ListingOperationStatus.Conflict,
                    "InvalidStatusTransition",
                    exception.Message);
            }
        }

        if (status == ListingStatus.Active && previousStatus != ListingStatus.Active)
        {
            await AddPotentialMatchNotificationsAsync(listing, cancellationToken);
            var publicationEventKey =
                $"listing-published:{listing.Id}:{listing.UpdatedAt!.Value.UtcTicks}";
            _dbContext.Notifications.Add(new Notification(
                listing.OwnerId,
                NotificationType.ListingPublished,
                "Listing published",
                "Your listing is now available in discovery.",
                $"/api/v1/listings/{listing.Id}",
                publicationEventKey));
        }
        else if (status == ListingStatus.Removed)
        {
            _dbContext.Notifications.Add(new Notification(
                listing.OwnerId,
                NotificationType.ListingRemoved,
                "Listing removed",
                "Your listing has been removed from discovery.",
                $"/api/v1/listings/{listing.Id}",
                $"listing-removed:{listing.Id}"));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ListingResult<ListingItem>.Success((await ToItemsAsync([listing], cancellationToken))[0]);
    }

    public async Task<ListingResult<bool>> SuspendAsync(
        Guid listingId,
        CancellationToken cancellationToken)
    {
        var listing = await _dbContext.Listings.SingleOrDefaultAsync(
            candidate => candidate.Id == listingId,
            cancellationToken);
        if (listing is null)
        {
            return ListingResult<bool>.Failure(ListingOperationStatus.NotFound);
        }

        if (listing.Status == ListingStatus.Suspended)
        {
            return ListingResult<bool>.Success(true);
        }

        try
        {
            listing.Suspend();
        }
        catch (InvalidOperationException exception)
        {
            return Failure<bool>(
                ListingOperationStatus.Conflict,
                "InvalidStatusTransition",
                exception.Message);
        }

        _dbContext.Notifications.Add(new Notification(
            listing.OwnerId,
            NotificationType.ListingSuspended,
            "Listing suspended",
            "Your listing is no longer visible in discovery.",
            $"/api/v1/listings/{listing.Id}",
            $"listing-suspended:{listing.Id}"));
        await _dbContext.SaveChangesAsync(cancellationToken);
        return ListingResult<bool>.Success(true);
    }

    private async Task AddPotentialMatchNotificationsAsync(
        Listing publishedListing,
        CancellationToken cancellationToken)
    {
        if (publishedListing.Intent == ListingIntent.SellOnly)
        {
            return;
        }

        var catalogue = await (from model in _dbContext.DeviceModels.AsNoTracking()
                               join brand in _dbContext.DeviceBrands.AsNoTracking()
                                   on model.BrandId equals brand.Id
                               where model.Id == publishedListing.DeviceModelId && brand.IsActive
                               select new { brand.Id, model.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (catalogue is null)
        {
            return;
        }

        var desiredModelIds = publishedListing.SwapPreferences
            .Where(preference => preference.DesiredModelId.HasValue)
            .Select(preference => preference.DesiredModelId!.Value)
            .Distinct()
            .ToArray();
        var desiredBrandIds = publishedListing.SwapPreferences
            .Where(preference => preference.DesiredBrandId.HasValue)
            .Select(preference => preference.DesiredBrandId!.Value)
            .Distinct()
            .ToArray();
        var now = DateTimeOffset.UtcNow;
        var recipientIds = await (
                from listing in _dbContext.Listings.AsNoTracking()
                join owner in _dbContext.Users.AsNoTracking() on listing.OwnerId equals owner.Id
                join model in _dbContext.DeviceModels.AsNoTracking() on listing.DeviceModelId equals model.Id
                join brand in _dbContext.DeviceBrands.AsNoTracking() on model.BrandId equals brand.Id
                where listing.OwnerId != publishedListing.OwnerId
                    && !owner.IsDisabled
                    && owner.EmailConfirmed
                    && listing.Status == ListingStatus.Active
                    && listing.ExpiresAt > now
                    && listing.Intent != ListingIntent.SellOnly
                    && brand.IsActive
                    && !_dbContext.BlockedUsers.Any(block =>
                        block.BlockerUserId == publishedListing.OwnerId
                            && block.BlockedUserId == listing.OwnerId
                        || block.BlockerUserId == listing.OwnerId
                            && block.BlockedUserId == publishedListing.OwnerId)
                    && (listing.SwapPreferences.Any(preference =>
                            preference.DesiredModelId == publishedListing.DeviceModelId
                            || preference.DesiredBrandId == catalogue.Id)
                        || desiredModelIds.Contains(listing.DeviceModelId)
                        || desiredBrandIds.Contains(brand.Id))
                select listing.OwnerId)
            .Distinct()
            .ToArrayAsync(cancellationToken);

        foreach (var recipientId in recipientIds)
        {
            _dbContext.Notifications.Add(new Notification(
                recipientId,
                NotificationType.PotentialMatch,
                "A possible swap match",
                $"A newly published {catalogue.Name} listing may match your preferences.",
                $"/api/v1/listings/{publishedListing.Id}",
                $"potential-match:{publishedListing.Id}:{recipientId}:{publishedListing.UpdatedAt!.Value.UtcTicks}"));
        }
    }

    public async Task<ListingResult<ImageUploadSignature>> CreateImageUploadSignatureAsync(
        Guid ownerId,
        Guid listingId,
        CancellationToken cancellationToken)
    {
        var listing = await _dbContext.Listings
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == listingId && candidate.OwnerId == ownerId,
                cancellationToken);
        if (listing is null)
        {
            return ListingResult<ImageUploadSignature>.Failure(ListingOperationStatus.NotFound);
        }

        if (listing.Status is ListingStatus.Removed or ListingStatus.Sold
            or ListingStatus.Swapped or ListingStatus.Suspended)
        {
            return Failure<ImageUploadSignature>(
                ListingOperationStatus.Conflict,
                "ListingNotEditable",
                "Images cannot be added to a sold, swapped, removed, or suspended listing.");
        }

        if (!_imageStorage.IsConfigured)
        {
            return ListingResult<ImageUploadSignature>.Failure(
                ListingOperationStatus.StorageUnavailable,
                [new ListingError("ImageStorageUnconfigured", "Cloudinary image storage is not configured.")]);
        }

        var imageCount = await _dbContext.ListingImages.CountAsync(
            image => image.ListingId == listingId,
            cancellationToken);
        if (imageCount >= MaximumImagesPerListing)
        {
            return Failure<ImageUploadSignature>(
                ListingOperationStatus.Conflict,
                "ImageLimit",
                $"A listing may have at most {MaximumImagesPerListing} images.");
        }

        var publicId = $"iswap/listings/{listingId:N}/{Guid.NewGuid():N}";
        try
        {
            return ListingResult<ImageUploadSignature>.Success(
                _imageStorage.CreateUploadSignature(publicId));
        }
        catch (InvalidOperationException)
        {
            return ListingResult<ImageUploadSignature>.Failure(
                ListingOperationStatus.StorageUnavailable,
                [new ListingError("ImageStorageUnconfigured", "Cloudinary image storage is not configured.")]);
        }
    }

    public async Task<ListingResult<ListingImageItem>> AttachImageAsync(
        Guid ownerId,
        Guid listingId,
        string publicId,
        long version,
        string uploadSignature,
        string format,
        long bytes,
        CancellationToken cancellationToken)
    {
        var listing = await _dbContext.Listings
            .Include(candidate => candidate.Images)
            .SingleOrDefaultAsync(candidate => candidate.Id == listingId && candidate.OwnerId == ownerId,
                cancellationToken);
        if (listing is null)
        {
            return ListingResult<ListingImageItem>.Failure(ListingOperationStatus.NotFound);
        }

        if (listing.Status is ListingStatus.Removed or ListingStatus.Sold
            or ListingStatus.Swapped or ListingStatus.Suspended)
        {
            return Failure<ListingImageItem>(
                ListingOperationStatus.Conflict,
                "ListingNotEditable",
                "Images cannot be added to a sold, swapped, removed, or suspended listing.");
        }

        var expectedPrefix = $"iswap/listings/{listingId:N}/";
        if (!publicId.StartsWith(expectedPrefix, StringComparison.Ordinal)
            || listing.Images.Any(image => image.PublicId == publicId))
        {
            return Failure<ListingImageItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidUpload",
                "The uploaded asset is not a new upload for this listing.");
        }

        if (listing.Images.Count >= MaximumImagesPerListing)
        {
            return Failure<ListingImageItem>(
                ListingOperationStatus.Conflict,
                "ImageLimit",
                $"A listing may have at most {MaximumImagesPerListing} images.");
        }

        if (!_imageStorage.IsConfigured)
        {
            return ListingResult<ListingImageItem>.Failure(ListingOperationStatus.StorageUnavailable);
        }

        UploadedListingImage uploadedImage;
        try
        {
            uploadedImage = await _imageStorage.VerifyUploadedImageAsync(
                publicId,
                version,
                uploadSignature,
                format,
                bytes,
                cancellationToken);
        }
        catch (InvalidUploadedImageException exception)
        {
            return Failure<ListingImageItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidUpload",
                exception.Message);
        }
        catch (ImageStorageUnavailableException)
        {
            return ListingResult<ListingImageItem>.Failure(
                ListingOperationStatus.StorageUnavailable,
                [new ListingError("ImageStorageUnavailable", "Cloudinary could not verify the uploaded asset.")]);
        }

        var image = new ListingImage(listingId, uploadedImage.PublicId, uploadedImage.Url, listing.Images.Count);
        _dbContext.ListingImages.Add(image);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return ListingResult<ListingImageItem>.Success(
            new ListingImageItem(image.Id, image.ImageUrl, image.DisplayOrder));
    }

    public async Task<ListingResult<bool>> DeleteImageAsync(
        Guid ownerId,
        Guid listingId,
        Guid imageId,
        CancellationToken cancellationToken)
    {
        var image = await _dbContext.ListingImages
            .SingleOrDefaultAsync(
                candidate => candidate.Id == imageId
                    && candidate.ListingId == listingId
                    && _dbContext.Listings.Any(listing =>
                        listing.Id == candidate.ListingId && listing.OwnerId == ownerId),
                cancellationToken);
        if (image is null)
        {
            return ListingResult<bool>.Failure(ListingOperationStatus.NotFound);
        }

        if (image.PublicId is not null && !_imageStorage.IsConfigured)
        {
            return ListingResult<bool>.Failure(
                ListingOperationStatus.StorageUnavailable,
                [new ListingError("ImageStorageUnconfigured", "Cloudinary image storage is not configured.")]);
        }

        try
        {
            if (image.PublicId is not null)
            {
                await _imageStorage.DeleteAsync(image.PublicId, cancellationToken);
            }
        }
        catch (ImageStorageUnavailableException)
        {
            return ListingResult<bool>.Failure(
                ListingOperationStatus.StorageUnavailable,
                [new ListingError("ImageStorageUnavailable", "Cloudinary could not delete the image; the listing record was preserved.")]);
        }

        _dbContext.ListingImages.Remove(image);
        await _dbContext.SaveChangesAsync(cancellationToken);

        var remainingImages = await _dbContext.ListingImages
            .Where(candidate => candidate.ListingId == listingId)
            .OrderBy(candidate => candidate.DisplayOrder)
            .ToArrayAsync(cancellationToken);
        for (var index = 0; index < remainingImages.Length; index++)
        {
            remainingImages[index].ChangeDisplayOrder(index + MaximumImagesPerListing);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        for (var index = 0; index < remainingImages.Length; index++)
        {
            remainingImages[index].ChangeDisplayOrder(index);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ListingResult<bool>.Success(true);
    }

    public async Task<ListingResult<bool>> RemoveAsync(
        Guid ownerId,
        Guid listingId,
        CancellationToken cancellationToken)
    {
        var listing = await _dbContext.Listings
            .SingleOrDefaultAsync(
                candidate => candidate.Id == listingId && candidate.OwnerId == ownerId,
                cancellationToken);
        if (listing is null)
        {
            return ListingResult<bool>.Failure(ListingOperationStatus.NotFound);
        }

        if (listing.Status != ListingStatus.Removed)
        {
            try
            {
                listing.ChangeStatus(ListingStatus.Removed);
            }
            catch (InvalidOperationException exception)
            {
                return Failure<bool>(
                    ListingOperationStatus.Conflict,
                    "InvalidStatusTransition",
                    exception.Message);
            }

            _dbContext.Notifications.Add(new Notification(
                listing.OwnerId,
                NotificationType.ListingRemoved,
                "Listing removed",
                "Your listing has been removed from discovery.",
                $"/api/v1/listings/{listing.Id}",
                $"listing-removed:{listing.Id}"));
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return ListingResult<bool>.Success(true);
    }

    private IQueryable<Listing> QueryListings(bool tracking = false)
    {
        var listings = _dbContext.Listings.AsQueryable();
        if (!tracking)
        {
            listings = listings.AsNoTracking();
        }

        return listings
            .Include(listing => listing.Images.OrderBy(image => image.DisplayOrder))
            .Include(listing => listing.SwapPreferences);
    }

    private async Task<List<ListingItem>> ToItemsAsync(
        IReadOnlyCollection<Listing> listings,
        CancellationToken cancellationToken)
    {
        if (listings.Count == 0)
        {
            return [];
        }

        var modelIds = listings.Select(listing => listing.DeviceModelId).Distinct().ToArray();
        var models = await (from model in _dbContext.DeviceModels.AsNoTracking()
                            join brand in _dbContext.DeviceBrands.AsNoTracking()
                                on model.BrandId equals brand.Id
                            where modelIds.Contains(model.Id)
                            select new { model.Id, ModelName = model.Name, BrandName = brand.Name })
            .ToDictionaryAsync(model => model.Id, cancellationToken);

        return listings.Select(listing =>
        {
            var model = models[listing.DeviceModelId];
            return new ListingItem(
                listing.Id,
                listing.OwnerId,
                listing.DeviceModelId,
                model.BrandName,
                model.ModelName,
                listing.Intent,
                listing.Condition,
                listing.Storage,
                listing.Colour,
                listing.NetworkStatus,
                listing.BatteryHealthPercentage,
                listing.AskingPriceKobo,
                listing.Description,
                listing.State,
                listing.City,
                listing.Status,
                listing.CreatedAt,
                listing.PublishedAt,
                listing.ExpiresAt,
                listing.Images.OrderBy(image => image.DisplayOrder)
                    .Select(image => new ListingImageItem(image.Id, image.ImageUrl, image.DisplayOrder)).ToArray(),
                listing.SwapPreferences.Select(preference => new ListingPreferenceItem(
                    preference.Id,
                    preference.DesiredBrandId,
                    preference.DesiredModelId,
                    preference.StoragePreference,
                    preference.MinimumCondition,
                    preference.MaximumAmountOwnerWillAddKobo,
                    preference.AmountOwnerExpectsToReceiveKobo,
                    preference.Notes)).ToArray(),
                listing.ConditionDisclosure);
        }).ToList();
    }

    private async Task<ListingResult<ListingItem>?> ValidateListingContentAsync(
        ListingIntent intent,
        DeviceCondition condition,
        NetworkStatus networkStatus,
        long? askingPriceKobo,
        ListingConditionDisclosure? conditionDisclosure,
        IReadOnlyList<ListingPreferenceInput> preferences,
        bool isPublishing,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(intent)
            || !Enum.IsDefined(condition)
            || !Enum.IsDefined(networkStatus))
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidListingEnum",
                "A listing contains an unsupported intent or condition.");
        }

        if (conditionDisclosure is not null)
        {
            var faults = conditionDisclosure.Faults ?? [];
            var repairs = conditionDisclosure.Repairs ?? [];
            var accessories = conditionDisclosure.IncludedAccessories ?? [];

            if (!Enum.IsDefined(conditionDisclosure.FaultStatus)
                || !Enum.IsDefined(conditionDisclosure.RepairHistoryStatus)
                || conditionDisclosure.OtherAccessoryNotes?.Length > 500
                || faults.Count > 20
                || repairs.Count > 20
                || accessories.Count > 20
                || (conditionDisclosure.FaultStatus == FaultDisclosureStatus.KnownFaults && faults.Count == 0)
                || (conditionDisclosure.FaultStatus == FaultDisclosureStatus.NoKnownFaults && faults.Count > 0)
                || (conditionDisclosure.RepairHistoryStatus == RepairHistoryStatus.HasRepairs && repairs.Count == 0)
                || (conditionDisclosure.RepairHistoryStatus == RepairHistoryStatus.NoKnownRepairs && repairs.Count > 0)
                || faults.Any(fault => fault is null
                    || !Enum.IsDefined(fault.Category)
                    || fault.Notes?.Length > 500
                    || (fault.Category == DeviceIssueCategory.Other && string.IsNullOrWhiteSpace(fault.Notes)))
                || repairs.Any(repair => repair is null
                    || !Enum.IsDefined(repair.Component)
                    || repair.Notes?.Length > 500
                    || (repair.Component == DeviceIssueCategory.Other && string.IsNullOrWhiteSpace(repair.Notes)))
                || accessories.Any(accessory => !Enum.IsDefined(accessory))
                || faults.Select(fault => fault.Category).Distinct().Count() != faults.Count
                || accessories.Distinct().Count() != accessories.Count
                || (accessories.Contains(IncludedAccessory.Other)
                    && string.IsNullOrWhiteSpace(conditionDisclosure.OtherAccessoryNotes)))
            {
                return Failure<ListingItem>(
                    ListingOperationStatus.InvalidInput,
                    "InvalidConditionDisclosure",
                    "Condition disclosures must use supported values and consistent status, item, and note fields.");
            }
        }

        if (preferences.Any(preference =>
            preference.MinimumCondition.HasValue
            && !Enum.IsDefined(preference.MinimumCondition.Value)))
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidSwapPreference",
                "A swap preference contains an unsupported condition.");
        }

        if (preferences.Count > MaximumPreferencesPerListing)
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "TooManySwapPreferences",
                $"A listing may have at most {MaximumPreferencesPerListing} swap preferences.");
        }

        if (isPublishing && intent == ListingIntent.SwapOnly && preferences.Count == 0)
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "SwapPreferenceRequired",
                "Swap-only listings require at least one swap preference before publishing.");
        }

        if (intent == ListingIntent.SellOnly && preferences.Count > 0)
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "SellOnlyHasSwapPreferences",
                "Sell-only listings cannot have swap preferences.");
        }

        if (intent == ListingIntent.SellOnly && askingPriceKobo is null)
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "AskingPriceRequired",
                "Sell-only listings require an asking price.");
        }

        if (preferences.Any(preference =>
            preference.DesiredBrandId is null && preference.DesiredModelId is null
            || preference.MaximumAmountOwnerWillAddKobo < 0
            || preference.AmountOwnerExpectsToReceiveKobo < 0))
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "InvalidSwapPreference",
                "Each swap preference requires a desired brand or model and non-negative amounts.");
        }

        var referencedBrandIds = preferences
            .Where(preference => preference.DesiredBrandId.HasValue)
            .Select(preference => preference.DesiredBrandId!.Value)
            .Distinct()
            .ToArray();
        var referencedModelIds = preferences
            .Where(preference => preference.DesiredModelId.HasValue)
            .Select(preference => preference.DesiredModelId!.Value)
            .Distinct()
            .ToArray();

        var validBrands = await _dbContext.DeviceBrands
            .Where(brand => brand.IsActive && referencedBrandIds.Contains(brand.Id))
            .Select(brand => brand.Id)
            .ToArrayAsync(cancellationToken);
        var validModels = await (from model in _dbContext.DeviceModels
                                 join brand in _dbContext.DeviceBrands
                                     on model.BrandId equals brand.Id
                                 where brand.IsActive && referencedModelIds.Contains(model.Id)
                                 select model.Id)
            .ToArrayAsync(cancellationToken);

        if (validBrands.Length != referencedBrandIds.Length || validModels.Length != referencedModelIds.Length)
        {
            return ListingResult<ListingItem>.Failure(ListingOperationStatus.NotFound);
        }

        var modelBrands = await _dbContext.DeviceModels
            .Where(model => referencedModelIds.Contains(model.Id))
            .Select(model => new { model.Id, model.BrandId })
            .ToDictionaryAsync(model => model.Id, model => model.BrandId, cancellationToken);
        if (preferences.Any(preference =>
            preference.DesiredBrandId.HasValue
            && preference.DesiredModelId.HasValue
            && modelBrands[preference.DesiredModelId.Value] != preference.DesiredBrandId.Value))
        {
            return Failure<ListingItem>(
                ListingOperationStatus.InvalidInput,
                "PreferenceBrandModelMismatch",
                "The desired model must belong to the desired brand.");
        }

        return null;
    }

    private async Task<Subscription?> GetActiveSubscriptionAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return await _dbContext.Subscriptions
            .Where(subscription => subscription.UserId == userId
                && (subscription.Status == SubscriptionStatus.Active
                    || subscription.Status == SubscriptionStatus.PastDue)
                && subscription.StartsAt <= now
                && subscription.EndsAt > now)
            .OrderByDescending(subscription => subscription.EndsAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private void AddPreferences(
        Listing listing,
        IEnumerable<ListingPreferenceInput> preferences)
    {
        foreach (var preference in preferences)
        {
            var swapPreference = new SwapPreference(
                listing.Id,
                preference.DesiredBrandId,
                preference.DesiredModelId,
                preference.StoragePreference,
                preference.MinimumCondition,
                preference.MaximumAmountOwnerWillAddKobo,
                preference.AmountOwnerExpectsToReceiveKobo,
                preference.Notes);
            listing.SwapPreferences.Add(swapPreference);
            _dbContext.SwapPreferences.Add(swapPreference);
        }
    }

    private static ListingPreferenceInput ToInput(SwapPreference preference) =>
        new(
            preference.DesiredBrandId,
            preference.DesiredModelId,
            preference.StoragePreference,
            preference.MinimumCondition,
            preference.MaximumAmountOwnerWillAddKobo,
            preference.AmountOwnerExpectsToReceiveKobo,
            preference.Notes);

    private static bool IsValidPage(int page, int pageSize) =>
        page > 0
        && pageSize is >= 1 and <= 100
        && (long)(page - 1) * pageSize <= int.MaxValue;

    private static ListingResult<T> InvalidPage<T>() =>
        Failure<T>(
            ListingOperationStatus.InvalidInput,
            "InvalidPagination",
            "Page must be positive and page size must be between 1 and 100.");

    private static ListingResult<T> Failure<T>(
        ListingOperationStatus status,
        string code,
        string description) =>
        ListingResult<T>.Failure(status, [new ListingError(code, description)]);
}
