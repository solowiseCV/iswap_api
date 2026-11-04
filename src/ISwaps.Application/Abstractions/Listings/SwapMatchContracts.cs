using ISwaps.Domain.Enums;

namespace ISwaps.Application.Abstractions.Listings;

public enum SwapMatchCategory
{
    DirectMatch,
    PreferenceMatch,
    PotentialMatch
}

public sealed record SwapMatchItem(
    Guid ListingId,
    Guid DeviceModelId,
    string BrandName,
    string ModelName,
    ListingIntent Intent,
    DeviceCondition Condition,
    string? Storage,
    string State,
    string City,
    long? AskingPriceKobo,
    SwapMatchCategory Category,
    int CompatibilityScore);
