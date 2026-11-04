using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class DeviceBrand : Entity
{
    private DeviceBrand()
    {
    }

    public DeviceBrand(string name, string slug)
    {
        Name = Required(name, nameof(name), 100);
        Slug = Required(slug, nameof(slug), 120);
        IsActive = true;
    }

    public string Name { get; private set; } = null!;
    public string Slug { get; private set; } = null!;
    public bool IsActive { get; private set; }

    public void Update(string name, string slug, bool isActive)
    {
        Name = Required(name, nameof(name), 100);
        Slug = Required(slug, nameof(slug), 120);
        IsActive = isActive;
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
}
