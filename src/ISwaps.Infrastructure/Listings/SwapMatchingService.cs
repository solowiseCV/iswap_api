using ISwaps.Application.Abstractions.Listings;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ISwaps.Infrastructure.Listings;

public sealed class SwapMatchingService(AppDbContext dbContext) : ISwapMatchingService
{
    private readonly AppDbContext _dbContext = dbContext;

    public async Task<ListingResult<ListingPage<SwapMatchItem>>> GetMatchesAsync(
        Guid ownerId,
        Guid? listingId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return Failure<ListingPage<SwapMatchItem>>(
                ListingOperationStatus.InvalidInput,
                "InvalidPagination",
                "Page must be positive and page size must be between 1 and 100.");
        }

        var now = DateTimeOffset.UtcNow;
        var ownedListings = _dbContext.Listings
            .AsNoTracking()
            .Include(listing => listing.SwapPreferences)
            .Where(listing => listing.OwnerId == ownerId);
        if (listingId.HasValue)
        {
            ownedListings = ownedListings.Where(listing => listing.Id == listingId.Value);
        }

        var sourceListings = await ownedListings
            .Where(listing => listing.Status == ListingStatus.Active
                && listing.ExpiresAt > now
                && listing.Intent != ListingIntent.SellOnly
                && listing.SwapPreferences.Any())
            .ToArrayAsync(cancellationToken);

        if (listingId.HasValue && sourceListings.Length == 0)
        {
            var ownedListingExists = await _dbContext.Listings.AnyAsync(
                listing => listing.Id == listingId.Value && listing.OwnerId == ownerId,
                cancellationToken);
            if (!ownedListingExists)
            {
                return ListingResult<ListingPage<SwapMatchItem>>.Failure(ListingOperationStatus.NotFound);
            }

            return Failure<ListingPage<SwapMatchItem>>(
                ListingOperationStatus.Conflict,
                "ListingNotMatchable",
                "Only active, unexpired listings with swap preferences can have matches.");
        }

        if (sourceListings.Length == 0)
        {
            return ListingResult<ListingPage<SwapMatchItem>>.Success(
                new ListingPage<SwapMatchItem>([], page, pageSize, 0));
        }

        var sourceModelIds = sourceListings.Select(listing => listing.DeviceModelId).Distinct().ToArray();
        var sourcePreferences = sourceListings.SelectMany(listing => listing.SwapPreferences).ToArray();
        var desiredModelIds = sourcePreferences
            .Where(preference => preference.DesiredModelId.HasValue)
            .Select(preference => preference.DesiredModelId!.Value)
            .Distinct()
            .ToArray();
        var desiredBrandIds = sourcePreferences
            .Where(preference => preference.DesiredBrandId.HasValue)
            .Select(preference => preference.DesiredBrandId!.Value)
            .Distinct()
            .ToArray();
        var sourceModels = await GetModelBrandsAsync(sourceModelIds, cancellationToken);
        var sourceBrandIds = sourceModels.Values
            .Select(model => model.BrandId)
            .Distinct()
            .ToArray();
        var excludedOwnerIds = await _dbContext.BlockedUsers
            .AsNoTracking()
            .Where(block => block.BlockerUserId == ownerId || block.BlockedUserId == ownerId)
            .Select(block => block.BlockerUserId == ownerId ? block.BlockedUserId : block.BlockerUserId)
            .Distinct()
            .ToArrayAsync(cancellationToken);

        var candidates = await (
                from listing in _dbContext.Listings.AsNoTracking().Include(item => item.SwapPreferences)
                join model in _dbContext.DeviceModels.AsNoTracking()
                    on listing.DeviceModelId equals model.Id
                join brand in _dbContext.DeviceBrands.AsNoTracking()
                    on model.BrandId equals brand.Id
                where listing.OwnerId != ownerId
                    && !excludedOwnerIds.Contains(listing.OwnerId)
                    && listing.Status == ListingStatus.Active
                    && listing.ExpiresAt > now
                    && listing.Intent != ListingIntent.SellOnly
                    && brand.IsActive
                    && (desiredModelIds.Contains(model.Id)
                        || desiredBrandIds.Contains(brand.Id)
                        || listing.SwapPreferences.Any(preference =>
                            preference.DesiredModelId.HasValue
                                && sourceModelIds.Contains(preference.DesiredModelId.Value)
                            || preference.DesiredBrandId.HasValue
                                && sourceBrandIds.Contains(preference.DesiredBrandId.Value)))
                select new MatchCandidate(listing, brand.Id, brand.Name, model.Name))
            .ToArrayAsync(cancellationToken);

        var matches = new Dictionary<Guid, ScoredMatch>();
        foreach (var source in sourceListings)
        {
            if (!sourceModels.TryGetValue(source.DeviceModelId, out var sourceModel))
            {
                continue;
            }

            foreach (var candidate in candidates)
            {
                var match = ScoreMatch(source, sourceModel.BrandId, candidate);
                if (match is null)
                {
                    continue;
                }

                if (!matches.TryGetValue(candidate.Listing.Id, out var existing)
                    || match.Score > existing.Score
                    || match.Score == existing.Score && (int)match.Category < (int)existing.Category)
                {
                    matches[candidate.Listing.Id] = match;
                }
            }
        }

        var ordered = matches.Values
            .OrderByDescending(match => match.Score)
            .ThenBy(match => match.Candidate.Listing.Id)
            .Select(match => new SwapMatchItem(
                match.Candidate.Listing.Id,
                match.Candidate.Listing.DeviceModelId,
                match.Candidate.BrandName,
                match.Candidate.ModelName,
                match.Candidate.Listing.Intent,
                match.Candidate.Listing.Condition,
                match.Candidate.Listing.Storage,
                match.Candidate.Listing.State,
                match.Candidate.Listing.City,
                match.Candidate.Listing.AskingPriceKobo,
                match.Category,
                match.Score))
            .ToArray();

        var totalCount = ordered.Length;
        var items = ordered
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .ToArray();
        return ListingResult<ListingPage<SwapMatchItem>>.Success(
            new ListingPage<SwapMatchItem>(items, page, pageSize, totalCount));
    }

    private async Task<Dictionary<Guid, ModelBrand>> GetModelBrandsAsync(
        Guid[] modelIds,
        CancellationToken cancellationToken) =>
        await (from model in _dbContext.DeviceModels.AsNoTracking()
               join brand in _dbContext.DeviceBrands.AsNoTracking()
                   on model.BrandId equals brand.Id
               where modelIds.Contains(model.Id) && brand.IsActive
               select new ModelBrand(model.Id, model.BrandId))
            .ToDictionaryAsync(model => model.ModelId, cancellationToken);

    private static ScoredMatch? ScoreMatch(
        Listing source,
        Guid sourceBrandId,
        MatchCandidate candidate)
    {
        var sourceDirections = source.SwapPreferences
            .Select(preference => ScorePreference(
                preference,
                candidate.Listing.DeviceModelId,
                candidate.BrandId,
                candidate.Listing.Storage,
                candidate.Listing.Condition))
            .Where(score => score is not null)
            .Select(score => score!)
            .ToArray();
        var reverseDirections = candidate.Listing.SwapPreferences
            .Select(preference => ScorePreference(
            preference,
                source.DeviceModelId,
                sourceBrandId,
                source.Storage,
                source.Condition))
            .Where(score => score is not null)
            .Select(score => score!)
            .ToArray();

        if (sourceDirections.Length == 0 && reverseDirections.Length == 0)
        {
            return null;
        }

        if (sourceDirections.Length == 0 || reverseDirections.Length == 0)
        {
            var oneWayScores = sourceDirections.Length == 0 ? reverseDirections : sourceDirections;
            return oneWayScores
            .Select(direction => new ScoredMatch(
                candidate,
                SwapMatchCategory.PotentialMatch,
                direction.Score))
            .Aggregate((best, current) => IsBetter(current, best) ? current : best);
        }

        ScoredMatch? best = null;
        foreach (var sourceDirection in sourceDirections)
        {
            foreach (var reverseDirection in reverseDirections)
            {
                var financialTerms = EvaluateFinancialTerms(
                    sourceDirection.Preference,
                    reverseDirection.Preference);
                var score = (sourceDirection.Score + reverseDirection.Score) / 2;
                if (financialTerms.ConstraintCount > 0)
                {
                    score += financialTerms.IsCompatible ? 10 : -10;
                }

                score = Math.Clamp(score, 0, 100);
                var termsMatch = sourceDirection.DeviceTermsMatch
                    && reverseDirection.DeviceTermsMatch
                    && financialTerms.IsCompatible;
                var category = sourceDirection.IsExactModel
                    && reverseDirection.IsExactModel
                    && termsMatch
                        ? SwapMatchCategory.DirectMatch
                        : SwapMatchCategory.PreferenceMatch;
                var reciprocalMatch = new ScoredMatch(candidate, category, score);
                if (IsBetter(reciprocalMatch, best))
                {
                    best = reciprocalMatch;
                }
            }
        }

        return best;
    }

    private static PreferenceScore? ScorePreference(
        SwapPreference preference,
        Guid targetModelId,
        Guid targetBrandId,
        string? targetStorage,
        DeviceCondition targetCondition)
    {
        if (preference.DesiredModelId.HasValue && preference.DesiredModelId.Value != targetModelId
            || preference.DesiredBrandId.HasValue && preference.DesiredBrandId.Value != targetBrandId)
        {
            return null;
        }

        var isExactModel = preference.DesiredModelId == targetModelId;
        var score = isExactModel ? 60 : 40;
        var deviceTermsMatch = true;
        if (preference.StoragePreference is not null)
        {
            var storageMatches = targetStorage is not null
                && string.Equals(
                    preference.StoragePreference,
                    targetStorage,
                    StringComparison.OrdinalIgnoreCase);
            score += storageMatches ? 15 : -10;
            deviceTermsMatch &= storageMatches;
        }

        if (preference.MinimumCondition.HasValue)
        {
            var conditionMatches = (int)targetCondition <= (int)preference.MinimumCondition.Value;
            score += conditionMatches ? 15 : -10;
            deviceTermsMatch &= conditionMatches;
        }

        return new PreferenceScore(preference, score, isExactModel, deviceTermsMatch);
    }

    private static FinancialTerms EvaluateFinancialTerms(
        SwapPreference first,
        SwapPreference second)
    {
        var constraintCount = 0;
        var compatible = true;

        if (first.AmountOwnerExpectsToReceiveKobo.HasValue)
        {
            constraintCount++;
            compatible &= second.MaximumAmountOwnerWillAddKobo.HasValue
                && second.MaximumAmountOwnerWillAddKobo.Value >= first.AmountOwnerExpectsToReceiveKobo.Value;
        }

        if (second.AmountOwnerExpectsToReceiveKobo.HasValue)
        {
            constraintCount++;
            compatible &= first.MaximumAmountOwnerWillAddKobo.HasValue
                && first.MaximumAmountOwnerWillAddKobo.Value >= second.AmountOwnerExpectsToReceiveKobo.Value;
        }

        return new FinancialTerms(constraintCount, compatible);
    }

    private static bool IsBetter(ScoredMatch candidate, ScoredMatch? current) =>
        current is null
        || candidate.Score > current.Score
        || candidate.Score == current.Score && (int)candidate.Category < (int)current.Category;

    private static bool IsValidPage(int page, int pageSize) =>
        page > 0
        && pageSize is >= 1 and <= 100
        && (long)(page - 1) * pageSize <= int.MaxValue;

    private static ListingResult<T> Failure<T>(
        ListingOperationStatus status,
        string code,
        string description) =>
        ListingResult<T>.Failure(status, [new ListingError(code, description)]);

    private sealed record MatchCandidate(
        Listing Listing,
        Guid BrandId,
        string BrandName,
        string ModelName);

    private sealed record ModelBrand(Guid ModelId, Guid BrandId);

    private sealed record PreferenceScore(
        SwapPreference Preference,
        int Score,
        bool IsExactModel,
        bool DeviceTermsMatch);

    private sealed record FinancialTerms(int ConstraintCount, bool IsCompatible);

    private sealed record ScoredMatch(MatchCandidate Candidate, SwapMatchCategory Category, int Score);
}
