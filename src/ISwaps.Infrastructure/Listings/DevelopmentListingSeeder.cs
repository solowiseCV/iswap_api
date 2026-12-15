using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ISwaps.Infrastructure.Listings;

public sealed class DevelopmentListingSeeder(
    AppDbContext dbContext,
    UserManager<ApplicationUser> userManager)
{
    private static readonly Guid OwnerId = Guid.Parse("70000000-0000-0000-0000-000000000001");
    private static readonly Guid AppleBrandId = Guid.Parse("10000000-0000-0000-0000-000000000001");

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await dbContext.Listings.AnyAsync(
                listing => listing.Description.StartsWith("Development mock:"),
                cancellationToken))
        {
            return;
        }

        var owner = await userManager.FindByIdAsync(OwnerId.ToString());
        if (owner is null)
        {
            owner = new ApplicationUser
            {
                Id = OwnerId,
                Email = "mock-owner@iswaps.local",
                UserName = "mock-owner@iswaps.local",
                EmailConfirmed = true,
            };
            var result = await userManager.CreateAsync(owner, "MockOwner!123");
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not create mock listing owner: {string.Join(", ", result.Errors.Select(error => error.Description))}");
            }
        }

        if (!await dbContext.UserProfiles.AnyAsync(profile => profile.Id == OwnerId, cancellationToken))
        {
            var profile = new UserProfile(OwnerId, "iSwaps Demo");
            profile.Update("iSwaps Demo", null, "Lagos", "Lagos");
            dbContext.UserProfiles.Add(profile);
        }

        var models = new[]
        {
            ("iPhone 17 Pro", "iphone-17-pro"),
            ("iPhone 16 Pro", "iphone-16-pro"),
            ("iPhone 6", "iphone-6"),
            ("iPhone 11 Pro", "iphone-11-pro"),
        };

        foreach (var (name, slug) in models)
        {
            if (!await dbContext.DeviceModels.AnyAsync(model => model.Slug == slug, cancellationToken))
            {
                dbContext.DeviceModels.Add(new DeviceModel(
                    AppleBrandId,
                    name,
                    slug,
                    new Dictionary<string, string> { ["Brand"] = "Apple" }));
                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        var mockListings = new[]
        {
            (
                ModelSlug: "iphone-17-pro",
                Price: 1_850_000L,
                Storage: "256GB",
                Colour: "Cosmic Orange",
                Description: "Development mock: iPhone 17 Pro in Cosmic Orange. Clean device, tested and ready for inspection.",
                ImageUrl: "https://images.unsplash.com/photo-1757709608566-4b9fd41a7af5?fm=jpg&q=85&w=1200&auto=format&fit=crop",
                PublicId: "mock-unsplash-iphone-17-pro"
            ),
            (
                ModelSlug: "iphone-16-pro",
                Price: 1_450_000L,
                Storage: "256GB",
                Colour: "Desert Titanium",
                Description: "Development mock: iPhone 16 Pro in Desert Titanium. Includes original-style box and charging cable.",
                ImageUrl: "https://images.unsplash.com/photo-1726587912121-ea21fcc57ff8?fm=jpg&q=85&w=1200&auto=format&fit=crop",
                PublicId: "mock-unsplash-iphone-16-pro"
            ),
            (
                ModelSlug: "iphone-6",
                Price: 85_000L,
                Storage: "64GB",
                Colour: "Silver",
                Description: "Development mock: iPhone 6 in silver. Vintage device shown for catalogue and discovery testing.",
                ImageUrl: "https://images.unsplash.com/photo-1616348436168-de43ad0db179?fm=jpg&q=85&w=1200&auto=format&fit=crop",
                PublicId: "mock-unsplash-iphone-6"
            ),
            (
                ModelSlug: "iphone-11-pro",
                Price: 420_000L,
                Storage: "128GB",
                Colour: "Midnight Green",
                Description: "Development mock: iPhone 11 Pro with triple-camera setup. Battery and accessories documented.",
                ImageUrl: "https://images.unsplash.com/photo-1592750475338-74b7b21085ab?fm=jpg&q=85&w=1200&auto=format&fit=crop",
                PublicId: "mock-unsplash-iphone-11-pro"
            ),
        };

        foreach (var mock in mockListings)
        {
            if (await dbContext.Listings.AnyAsync(
                    listing => listing.Description == mock.Description,
                    cancellationToken))
            {
                continue;
            }

            var model = await dbContext.DeviceModels.SingleAsync(
                deviceModel => deviceModel.Slug == mock.ModelSlug,
                cancellationToken);
            var listing = new Listing(
                OwnerId,
                model.Id,
                ListingIntent.SwapOrSell,
                DeviceCondition.Good,
                mock.Storage,
                mock.Colour,
                NetworkStatus.Unlocked,
                90,
                mock.Price,
                mock.Description,
                "Lagos",
                "Lagos",
                ListingConditionDisclosure.Unknown);
            listing.ChangeStatus(ListingStatus.Active);
            listing.SetExpiry(DateTimeOffset.UtcNow.AddYears(1));
            listing.Images.Add(new ListingImage(
                listing.Id,
                mock.PublicId,
                mock.ImageUrl,
                0));
            dbContext.Listings.Add(listing);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
