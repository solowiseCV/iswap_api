using ISwaps.Domain.Common;
using ISwaps.Domain.Enums;

namespace ISwaps.Domain.Entities;

public sealed class Listing : Entity
{
    private Listing()
    {
    }

    public Listing(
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
        ListingConditionDisclosure? conditionDisclosure = null)
    {
        if (ownerId == Guid.Empty || deviceModelId == Guid.Empty)
        {
            throw new ArgumentException("A listing requires an owner and device model.");
        }

        if (batteryHealthPercentage is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(batteryHealthPercentage));
        }

        if (askingPriceKobo < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(askingPriceKobo));
        }

        OwnerId = ownerId;
        DeviceModelId = deviceModelId;
        Intent = intent;
        Condition = condition;
        Storage = Optional(storage, 50);
        Colour = Optional(colour, 80);
        NetworkStatus = networkStatus;
        BatteryHealthPercentage = batteryHealthPercentage;
        AskingPriceKobo = askingPriceKobo;
        Description = Required(description, nameof(description), 4000);
        State = Required(state, nameof(state), 100);
        City = Required(city, nameof(city), 100);
        ConditionDisclosure = conditionDisclosure ?? ListingConditionDisclosure.Unknown;
        Status = ListingStatus.Draft;
    }

    public Guid OwnerId { get; private set; }
    public Guid DeviceModelId { get; private set; }
    public ListingIntent Intent { get; private set; }
    public DeviceCondition Condition { get; private set; }
    public string? Storage { get; private set; }
    public string? Colour { get; private set; }
    public NetworkStatus NetworkStatus { get; private set; }
    public int? BatteryHealthPercentage { get; private set; }
    public long? AskingPriceKobo { get; private set; }
    public string Description { get; private set; } = null!;
    public ListingConditionDisclosure ConditionDisclosure { get; private set; } = ListingConditionDisclosure.Unknown;
    public string State { get; private set; } = null!;
    public string City { get; private set; } = null!;
    public ListingStatus Status { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public ICollection<ListingImage> Images { get; private set; } = new List<ListingImage>();
    public ICollection<SwapPreference> SwapPreferences { get; private set; } = new List<SwapPreference>();

    public void Update(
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
        ListingConditionDisclosure? conditionDisclosure = null)
    {
        if (deviceModelId == Guid.Empty)
        {
            throw new ArgumentException("A listing requires a device model.", nameof(deviceModelId));
        }

        if (batteryHealthPercentage is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(batteryHealthPercentage));
        }

        if (askingPriceKobo < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(askingPriceKobo));
        }

        DeviceModelId = deviceModelId;
        Intent = intent;
        Condition = condition;
        Storage = Optional(storage, 50);
        Colour = Optional(colour, 80);
        NetworkStatus = networkStatus;
        BatteryHealthPercentage = batteryHealthPercentage;
        AskingPriceKobo = askingPriceKobo;
        Description = Required(description, nameof(description), 4000);
        State = Required(state, nameof(state), 100);
        City = Required(city, nameof(city), 100);
        if (conditionDisclosure is not null)
        {
            ConditionDisclosure = conditionDisclosure;
        }
        MarkUpdated();
    }

    public void ChangeStatus(ListingStatus status)
    {
        var allowed = Status switch
        {
            ListingStatus.Draft => status is ListingStatus.Active or ListingStatus.Removed,
            ListingStatus.Active => status is ListingStatus.Paused
                or ListingStatus.InactiveSubscription
                or ListingStatus.Sold
                or ListingStatus.Swapped
                or ListingStatus.Removed,
            ListingStatus.Paused => status is ListingStatus.Active or ListingStatus.Removed,
            ListingStatus.InactiveSubscription => status is ListingStatus.Active or ListingStatus.Removed,
            ListingStatus.Sold or ListingStatus.Swapped => status == ListingStatus.Removed,
            ListingStatus.Suspended => status == ListingStatus.Removed,
            ListingStatus.Removed => false,
            _ => false
        };
        if (!allowed)
        {
            throw new InvalidOperationException($"A listing cannot transition from {Status} to {status}.");
        }

        Status = status;
        if (status == ListingStatus.Active && PublishedAt is null)
        {
            PublishedAt = DateTimeOffset.UtcNow;
        }

        MarkUpdated();
    }

    public void Suspend()
    {
        if (Status != ListingStatus.Active)
        {
            throw new InvalidOperationException("Only an active listing can be suspended.");
        }

        Status = ListingStatus.Suspended;
        MarkUpdated();
    }

    public void SetExpiry(DateTimeOffset expiresAt)
    {
        if (expiresAt.Offset != TimeSpan.Zero || expiresAt <= DateTimeOffset.UtcNow)
        {
            throw new ArgumentException("Listing expiry must be a future UTC timestamp.", nameof(expiresAt));
        }

        ExpiresAt = expiresAt;
        MarkUpdated();
    }

    private static string Required(string value, string name, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maximumLength)
        {
            throw new ArgumentException($"A value of 1-{maximumLength} characters is required.", name);
        }

        return value.Trim();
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
