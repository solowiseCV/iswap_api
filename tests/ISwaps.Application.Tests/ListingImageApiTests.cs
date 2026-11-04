using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ISwaps.Application.Abstractions.Listings;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ISwaps.Application.Tests;

public sealed class ListingImageApiTests
{
    [Fact]
    public async Task Image_uploads_enforce_listing_limit_and_reorder_after_deletion()
    {
        var imageStorage = new FakeListingImageStorage();
        using var factory = new AccountApiFactory(imageStorage);
        using var client = factory.CreateClient();
        var email = $"listing-images-{Guid.NewGuid():N}@example.test";
        const string password = "Strong-Password-123!";
        var userId = Guid.Empty;

        try
        {
            var registration = await client.PostAsJsonAsync("/api/v1/auth/register", new
            {
                email,
                displayName = "Image Test",
                password
            });
            Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
            using var registrationJson = JsonDocument.Parse(await registration.Content.ReadAsStringAsync());
            userId = registrationJson.RootElement.GetProperty("userId").GetGuid();

            var verification = await client.PostAsJsonAsync("/api/v1/auth/verify-email", new
            {
                email,
                token = factory.EmailSender.GetLatestToken(email, "verification")
            });
            Assert.Equal(HttpStatusCode.NoContent, verification.StatusCode);
            var login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            using var loginJson = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                loginJson.RootElement.GetProperty("accessToken").GetString());

            Guid modelId;
            using (var scope = factory.Services.CreateScope())
            {
                var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                modelId = database.DeviceModels.Select(model => model.Id).First();
            }

            var createListing = await client.PostAsJsonAsync("/api/v1/listings", new
            {
                deviceModelId = modelId,
                intent = "SwapOrSell",
                condition = "Good",
                networkStatus = "Unlocked",
                description = "Image upload test listing",
                state = "Lagos",
                city = "Lagos",
                swapPreferences = Array.Empty<object>()
            });
            Assert.Equal(HttpStatusCode.Created, createListing.StatusCode);
            using var listingJson = JsonDocument.Parse(await createListing.Content.ReadAsStringAsync());
            var listingId = listingJson.RootElement.GetProperty("id").GetGuid();

            var imageIds = new List<Guid>();
            for (var index = 0; index < 8; index++)
            {
                var signature = await client.PostAsync(
                    $"/api/v1/listings/{listingId}/images/upload-signature",
                    content: null);
                Assert.Equal(HttpStatusCode.OK, signature.StatusCode);
                using var signatureJson = JsonDocument.Parse(await signature.Content.ReadAsStringAsync());
                var publicId = signatureJson.RootElement.GetProperty("publicId").GetString()!;

                var attach = await client.PostAsJsonAsync(
                    $"/api/v1/listings/{listingId}/images",
                    new
                    {
                        publicId,
                        version = index + 1,
                        signature = "verified-signature",
                        format = "webp",
                        bytes = 1024
                    });
                Assert.Equal(HttpStatusCode.Created, attach.StatusCode);
                using var imageJson = JsonDocument.Parse(await attach.Content.ReadAsStringAsync());
                imageIds.Add(imageJson.RootElement.GetProperty("id").GetGuid());
            }

            var overLimit = await client.PostAsync(
                $"/api/v1/listings/{listingId}/images/upload-signature",
                content: null);
            Assert.Equal(HttpStatusCode.Conflict, overLimit.StatusCode);

            var delete = await client.DeleteAsync(
                $"/api/v1/listings/{listingId}/images/{imageIds[0]}");
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
            Assert.Equal(1, imageStorage.DeleteCount);

            var listing = await client.GetAsync($"/api/v1/listings/{listingId}");
            Assert.Equal(HttpStatusCode.OK, listing.StatusCode);
            using var remainingImages = JsonDocument.Parse(await listing.Content.ReadAsStringAsync());
            var images = remainingImages.RootElement.GetProperty("images");
            Assert.Equal(7, images.GetArrayLength());
            Assert.Equal(
                Enumerable.Range(0, 7),
                images.EnumerateArray().Select(image => image.GetProperty("displayOrder").GetInt32()));
        }
        finally
        {
            await AccountApiTests.DeleteUserAsync(factory, userId);
        }
    }

    private sealed class FakeListingImageStorage : IListingImageStorage
    {
        public bool IsConfigured => true;
        public int DeleteCount { get; private set; }

        public ImageUploadSignature CreateUploadSignature(string publicId) =>
            new(
                "test-cloud",
                "test-key",
                "https://upload.example.test/image",
                1,
                publicId,
                "signature",
                "preset",
                ["jpg", "jpeg", "png", "webp"],
                10 * 1024 * 1024);

        public Task<UploadedListingImage> VerifyUploadedImageAsync(
            string publicId,
            long version,
            string uploadSignature,
            string format,
            long bytes,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (uploadSignature != "verified-signature" || format != "webp" || bytes != 1024)
            {
                throw new InvalidUploadedImageException("Invalid test upload.");
            }

            return Task.FromResult(new UploadedListingImage(
                publicId,
                $"https://res.cloudinary.com/test-cloud/image/upload/v{version}/{publicId}.webp"));
        }

        public Task DeleteAsync(string publicId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DeleteCount++;
            return Task.CompletedTask;
        }
    }
}
