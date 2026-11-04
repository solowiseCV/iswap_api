using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class DeviceModel : Entity
{
    private DeviceModel()
    {
    }

    public DeviceModel(
        Guid brandId,
        string name,
        string slug,
        IReadOnlyDictionary<string, string>? specifications = null)
    {
        if (brandId == Guid.Empty)
        {
            throw new ArgumentException("A device model must belong to a brand.", nameof(brandId));
        }

        BrandId = brandId;
        Name = Required(name, nameof(name), 160);
        Slug = Required(slug, nameof(slug), 180);
        Specifications = specifications is null
            ? []
            : new Dictionary<string, string>(specifications);
    }

    public Guid BrandId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Slug { get; private set; } = null!;
    public Dictionary<string, string> Specifications { get; private set; } = [];

    public void Update(
        Guid brandId,
        string name,
        string slug,
        IReadOnlyDictionary<string, string> specifications)
    {
        if (brandId == Guid.Empty)
        {
            throw new ArgumentException("A device model must belong to a brand.", nameof(brandId));
        }

        ArgumentNullException.ThrowIfNull(specifications);
        BrandId = brandId;
        Name = Required(name, nameof(name), 160);
        Slug = Required(slug, nameof(slug), 180);
        Specifications = new Dictionary<string, string>(specifications);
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
