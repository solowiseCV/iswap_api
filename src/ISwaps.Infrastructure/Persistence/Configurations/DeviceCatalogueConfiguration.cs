using System.Text.Json;
using ISwaps.Domain.Entities;
using ISwaps.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ISwaps.Infrastructure.Persistence.Configurations;

public sealed class DeviceBrandConfiguration : IEntityTypeConfiguration<DeviceBrand>
{
    public void Configure(EntityTypeBuilder<DeviceBrand> builder)
    {
        builder.ToTable("DeviceBrands");
        builder.HasKey(brand => brand.Id);
        builder.Property(brand => brand.Name).HasMaxLength(100).IsRequired();
        builder.Property(brand => brand.Slug).HasMaxLength(120).IsRequired();
        builder.HasIndex(brand => brand.Slug).IsUnique();
        builder.HasIndex(brand => brand.Name).IsUnique();
        builder.HasData(
            Brand("Apple", "apple", "10000000-0000-0000-0000-000000000001"),
            Brand("Samsung", "samsung", "10000000-0000-0000-0000-000000000002"),
            Brand("Google", "google", "10000000-0000-0000-0000-000000000003"),
            Brand("Tecno", "tecno", "10000000-0000-0000-0000-000000000004"),
            Brand("Infinix", "infinix", "10000000-0000-0000-0000-000000000005"),
            Brand("Xiaomi", "xiaomi", "10000000-0000-0000-0000-000000000006"),
            Brand("Oppo", "oppo", "10000000-0000-0000-0000-000000000007"),
            Brand("Vivo", "vivo", "10000000-0000-0000-0000-000000000008"),
            Brand("OnePlus", "oneplus", "10000000-0000-0000-0000-000000000009"));
    }

    private static object Brand(string name, string slug, string id) => new
    {
        Id = Guid.Parse(id),
        CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        UpdatedAt = (DateTimeOffset?)null,
        Name = name,
        Slug = slug,
        IsActive = true
    };
}

public sealed class DeviceModelConfiguration : IEntityTypeConfiguration<DeviceModel>
{
    public void Configure(EntityTypeBuilder<DeviceModel> builder)
    {
        builder.ToTable("DeviceModels");
        builder.HasKey(model => model.Id);
        builder.Property(model => model.Name).HasMaxLength(160).IsRequired();
        builder.Property(model => model.Slug).HasMaxLength(180).IsRequired();
        var specifications = builder.Property(model => model.Specifications)
            .HasColumnType("jsonb")
            .HasConversion(
                value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
                value => JsonSerializer.Deserialize<Dictionary<string, string>>(value, (JsonSerializerOptions?)null)
                    ?? new Dictionary<string, string>());
        specifications.Metadata.SetValueComparer(new ValueComparer<Dictionary<string, string>>(
            (left, right) => JsonSerializer.Serialize(left, (JsonSerializerOptions?)null)
                == JsonSerializer.Serialize(right, (JsonSerializerOptions?)null),
            value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null).GetHashCode(),
            value => new Dictionary<string, string>(value)));
        builder.HasIndex(model => new { model.BrandId, model.Slug }).IsUnique();
        builder.HasOne<DeviceBrand>().WithMany().HasForeignKey(model => model.BrandId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasData(
            Model("iPhone 15", "iphone-15", "10000000-0000-0000-0000-000000000001", "20000000-0000-0000-0000-000000000001"),
            Model("Galaxy S24", "galaxy-s24", "10000000-0000-0000-0000-000000000002", "20000000-0000-0000-0000-000000000002"),
            Model("Pixel 8", "pixel-8", "10000000-0000-0000-0000-000000000003", "20000000-0000-0000-0000-000000000003"),
            Model("Spark 20", "spark-20", "10000000-0000-0000-0000-000000000004", "20000000-0000-0000-0000-000000000004"),
            Model("Note 40", "note-40", "10000000-0000-0000-0000-000000000005", "20000000-0000-0000-0000-000000000005"),
            Model("Redmi Note 13", "redmi-note-13", "10000000-0000-0000-0000-000000000006", "20000000-0000-0000-0000-000000000006"),
            Model("Reno 11", "reno-11", "10000000-0000-0000-0000-000000000007", "20000000-0000-0000-0000-000000000007"),
            Model("V30", "v30", "10000000-0000-0000-0000-000000000008", "20000000-0000-0000-0000-000000000008"),
            Model("12", "12", "10000000-0000-0000-0000-000000000009", "20000000-0000-0000-0000-000000000009"));
    }

    private static object Model(string name, string slug, string brandId, string id) => new
    {
        Id = Guid.Parse(id),
        CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        UpdatedAt = (DateTimeOffset?)null,
        BrandId = Guid.Parse(brandId),
        Name = name,
        Slug = slug,
        Specifications = new Dictionary<string, string>()
    };
}

public sealed class DeviceModelSuggestionConfiguration : IEntityTypeConfiguration<DeviceModelSuggestion>
{
    public void Configure(EntityTypeBuilder<DeviceModelSuggestion> builder)
    {
        builder.ToTable("DeviceModelSuggestions", table =>
            table.HasCheckConstraint(
                "CK_DeviceModelSuggestions_ApprovalHasModel",
                "\"Status\" <> 'Approved' OR \"DeviceModelId\" IS NOT NULL"));
        builder.HasKey(suggestion => suggestion.Id);
        builder.Property(suggestion => suggestion.ModelName).HasMaxLength(160).IsRequired();
        builder.Property(suggestion => suggestion.Status).HasConversion<string>().HasMaxLength(30);
        builder.HasIndex(suggestion => new { suggestion.BrandId, suggestion.ModelName, suggestion.Status });
        builder.HasOne<DeviceBrand>().WithMany().HasForeignKey(suggestion => suggestion.BrandId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(suggestion => suggestion.SuggestedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(suggestion => suggestion.ReviewedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeviceModel>().WithMany().HasForeignKey(suggestion => suggestion.DeviceModelId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
