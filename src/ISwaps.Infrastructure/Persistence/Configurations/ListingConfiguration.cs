using ISwaps.Domain.Entities;
using System.Text.Json;
using System.Text.Json.Serialization;
using ISwaps.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ISwaps.Infrastructure.Persistence.Configurations;

public sealed class ListingConfiguration : IEntityTypeConfiguration<Listing>
{
    private static readonly JsonSerializerOptions ConditionDisclosureJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public void Configure(EntityTypeBuilder<Listing> builder)
    {
        builder.ToTable("Listings", table =>
        {
            table.HasCheckConstraint("CK_Listings_AskingPriceKobo", "\"AskingPriceKobo\" IS NULL OR \"AskingPriceKobo\" >= 0");
            table.HasCheckConstraint("CK_Listings_BatteryHealth", "\"BatteryHealthPercentage\" IS NULL OR \"BatteryHealthPercentage\" BETWEEN 0 AND 100");
        });
        builder.HasKey(listing => listing.Id);
        builder.Property(listing => listing.Intent).HasConversion<string>().HasMaxLength(30);
        builder.Property(listing => listing.Condition).HasConversion<string>().HasMaxLength(30);
        builder.Property(listing => listing.NetworkStatus).HasConversion<string>().HasMaxLength(30);
        builder.Property(listing => listing.Status).HasConversion<string>().HasMaxLength(40);
        builder.Property(listing => listing.Storage).HasMaxLength(50);
        builder.Property(listing => listing.Colour).HasMaxLength(80);
        builder.Property(listing => listing.Description).HasMaxLength(4000).IsRequired();
        builder.Property(listing => listing.ConditionDisclosure)
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{\"faultStatus\":\"NotFullyChecked\",\"faults\":[],\"repairHistoryStatus\":\"Unknown\",\"repairs\":[],\"includedAccessories\":[],\"otherAccessoryNotes\":null}'::jsonb")
            .HasConversion(new ValueConverter<ListingConditionDisclosure, string>(
                value => SerializeConditionDisclosure(value),
                value => DeserializeConditionDisclosure(value)))
            .Metadata.SetValueComparer(new ValueComparer<ListingConditionDisclosure>(
                (left, right) => SerializeConditionDisclosure(left) == SerializeConditionDisclosure(right),
                value => SerializeConditionDisclosure(value).GetHashCode(),
                value => DeserializeConditionDisclosure(SerializeConditionDisclosure(value))));
        builder.Property(listing => listing.State).HasMaxLength(100).IsRequired();
        builder.Property(listing => listing.City).HasMaxLength(100).IsRequired();
        builder.HasIndex(listing => new { listing.OwnerId, listing.Status });
        builder.HasIndex(listing => new { listing.DeviceModelId, listing.Status });
        builder.HasIndex(listing => new { listing.Status, listing.ExpiresAt, listing.PublishedAt, listing.Id });
        builder.HasIndex(listing => new { listing.Status, listing.State, listing.City, listing.PublishedAt });
        builder.HasIndex(listing => new { listing.Status, listing.Intent, listing.PublishedAt });
        builder.HasIndex(listing => new { listing.Status, listing.Condition, listing.Storage });
        builder.HasIndex(listing => new { listing.Status, listing.AskingPriceKobo });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(listing => listing.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeviceModel>().WithMany().HasForeignKey(listing => listing.DeviceModelId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static string SerializeConditionDisclosure(ListingConditionDisclosure? value) =>
        JsonSerializer.Serialize(value ?? ListingConditionDisclosure.Unknown, ConditionDisclosureJsonOptions);

    private static ListingConditionDisclosure DeserializeConditionDisclosure(string value) =>
        JsonSerializer.Deserialize<ListingConditionDisclosure>(value, ConditionDisclosureJsonOptions)
        ?? ListingConditionDisclosure.Unknown;
}

public sealed class SavedListingConfiguration : IEntityTypeConfiguration<SavedListing>
{
    public void Configure(EntityTypeBuilder<SavedListing> builder)
    {
        builder.ToTable("SavedListings");
        builder.HasKey(savedListing => savedListing.Id);
        builder.HasIndex(savedListing => new { savedListing.UserId, savedListing.ListingId })
            .IsUnique()
            .HasDatabaseName("UX_SavedListings_UserId_ListingId");
        builder.HasIndex(savedListing => new { savedListing.UserId, savedListing.CreatedAt });
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(savedListing => savedListing.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Listing>()
            .WithMany()
            .HasForeignKey(savedListing => savedListing.ListingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ListingImageConfiguration : IEntityTypeConfiguration<ListingImage>
{
    public void Configure(EntityTypeBuilder<ListingImage> builder)
    {
        builder.ToTable("ListingImages", table =>
            table.HasCheckConstraint("CK_ListingImages_DisplayOrder", "\"DisplayOrder\" >= 0"));
        builder.HasKey(image => image.Id);
        builder.Property(image => image.PublicId).HasMaxLength(255);
        builder.Property(image => image.ImageUrl).HasMaxLength(2048).IsRequired();
        builder.HasIndex(image => new { image.ListingId, image.DisplayOrder }).IsUnique();
        builder.HasIndex(image => image.PublicId).IsUnique();
        builder.HasOne<Listing>().WithMany(listing => listing.Images).HasForeignKey(image => image.ListingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SwapPreferenceConfiguration : IEntityTypeConfiguration<SwapPreference>
{
    public void Configure(EntityTypeBuilder<SwapPreference> builder)
    {
        builder.ToTable("SwapPreferences", table =>
        {
            table.HasCheckConstraint(
                "CK_SwapPreferences_DesiredDevice",
                "\"DesiredBrandId\" IS NOT NULL OR \"DesiredModelId\" IS NOT NULL");
            table.HasCheckConstraint(
                "CK_SwapPreferences_NonNegativeAmounts",
                "(\"MaximumAmountOwnerWillAddKobo\" IS NULL OR \"MaximumAmountOwnerWillAddKobo\" >= 0) AND (\"AmountOwnerExpectsToReceiveKobo\" IS NULL OR \"AmountOwnerExpectsToReceiveKobo\" >= 0)");
        });
        builder.HasKey(preference => preference.Id);
        builder.Property(preference => preference.StoragePreference).HasMaxLength(50);
        builder.Property(preference => preference.MinimumCondition).HasConversion<string>().HasMaxLength(30);
        builder.Property(preference => preference.Notes).HasMaxLength(1000);
        builder.HasOne<Listing>().WithMany(listing => listing.SwapPreferences)
            .HasForeignKey(preference => preference.ListingId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<DeviceBrand>().WithMany().HasForeignKey(preference => preference.DesiredBrandId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DeviceModel>().WithMany().HasForeignKey(preference => preference.DesiredModelId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
