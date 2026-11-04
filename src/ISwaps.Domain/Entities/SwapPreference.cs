using ISwaps.Domain.Common;
using ISwaps.Domain.Enums;

namespace ISwaps.Domain.Entities;

public sealed class SwapPreference : Entity
{
    private SwapPreference()
    {
    }

    public SwapPreference(
        Guid listingId,
        Guid? desiredBrandId,
        Guid? desiredModelId,
        string? storagePreference,
        DeviceCondition? minimumCondition,
        long? maximumAmountOwnerWillAddKobo,
        long? amountOwnerExpectsToReceiveKobo,
        string? notes)
    {
        if (listingId == Guid.Empty || (desiredBrandId is null && desiredModelId is null))
        {
            throw new ArgumentException("A preference requires a listing and a desired brand or model.");
        }

        if (maximumAmountOwnerWillAddKobo < 0 || amountOwnerExpectsToReceiveKobo < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumAmountOwnerWillAddKobo));
        }

        ListingId = listingId;
        DesiredBrandId = desiredBrandId;
        DesiredModelId = desiredModelId;
        StoragePreference = Optional(storagePreference, 50);
        MinimumCondition = minimumCondition;
        MaximumAmountOwnerWillAddKobo = maximumAmountOwnerWillAddKobo;
        AmountOwnerExpectsToReceiveKobo = amountOwnerExpectsToReceiveKobo;
        Notes = Optional(notes, 1000);
    }

    public Guid ListingId { get; private set; }
    public Guid? DesiredBrandId { get; private set; }
    public Guid? DesiredModelId { get; private set; }
    public string? StoragePreference { get; private set; }
    public DeviceCondition? MinimumCondition { get; private set; }
    public long? MaximumAmountOwnerWillAddKobo { get; private set; }
    public long? AmountOwnerExpectsToReceiveKobo { get; private set; }
    public string? Notes { get; private set; }

    public void Update(
        Guid? desiredBrandId,
        Guid? desiredModelId,
        string? storagePreference,
        DeviceCondition? minimumCondition,
        long? maximumAmountOwnerWillAddKobo,
        long? amountOwnerExpectsToReceiveKobo,
        string? notes)
    {
        if (desiredBrandId is null && desiredModelId is null)
        {
            throw new ArgumentException("A preference requires a desired brand or model.");
        }

        if (maximumAmountOwnerWillAddKobo < 0 || amountOwnerExpectsToReceiveKobo < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumAmountOwnerWillAddKobo));
        }

        DesiredBrandId = desiredBrandId;
        DesiredModelId = desiredModelId;
        StoragePreference = Optional(storagePreference, 50);
        MinimumCondition = minimumCondition;
        MaximumAmountOwnerWillAddKobo = maximumAmountOwnerWillAddKobo;
        AmountOwnerExpectsToReceiveKobo = amountOwnerExpectsToReceiveKobo;
        Notes = Optional(notes, 1000);
        MarkUpdated();
    }

    private static string? Optional(string? value, int maximumLength)
    {
        var trimmed = value?.Trim();
        if (trimmed?.Length > maximumLength)
        {
            throw new ArgumentException($"Value cannot exceed {maximumLength} characters.");
        }

        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
