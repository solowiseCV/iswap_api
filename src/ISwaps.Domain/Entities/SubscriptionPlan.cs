using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class SubscriptionPlan : Entity
{
    private SubscriptionPlan()
    {
    }

    public SubscriptionPlan(string name, long amountKobo, int durationDays = 30)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            throw new ArgumentException("Plan name is required and must be at most 100 characters.", nameof(name));
        }

        if (amountKobo < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountKobo));
        }

        if (durationDays <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(durationDays));
        }

        Name = name.Trim();
        AmountKobo = amountKobo;
        DurationDays = durationDays;
        IsActive = true;
    }

    public string Name { get; private set; } = null!;
    public long AmountKobo { get; private set; }
    public int DurationDays { get; private set; }
    public bool IsActive { get; private set; }

    public void Update(long amountKobo, int durationDays)
        => Update(Name, amountKobo, durationDays, IsActive);

    public void Update(string name, long amountKobo, int durationDays, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            throw new ArgumentException("Plan name is required and must be at most 100 characters.", nameof(name));
        }

        if (amountKobo <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amountKobo));
        }

        if (durationDays <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(durationDays));
        }

        Name = name.Trim();
        AmountKobo = amountKobo;
        DurationDays = durationDays;
        IsActive = isActive;
        MarkUpdated();
    }
}
