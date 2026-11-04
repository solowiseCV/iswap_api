using System.Net;
using System.Security.Cryptography;
using System.Text;
using ISwaps.Application.Abstractions.Listings;
using ISwaps.Infrastructure.Listings;
using Microsoft.Extensions.Configuration;

namespace ISwaps.Application.Tests;

public sealed class CloudinaryListingImageStorageTests
{
    private const string ApiKey = "test-api-key";
    private const string ApiSecret = "test-api-secret";

    [Fact]
    public async Task Signs_upload_and_verifies_actual_cloudinary_asset_metadata()
    {
        const string publicId = "iswap/listings/listing/image";
        const long version = 1730000000;
        const long bytes = 4096;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Contains("resources/image/upload", request.RequestUri!.AbsolutePath);
            Assert.Contains(Uri.EscapeDataString(publicId), request.RequestUri.Query);
            Assert.Equal(
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ApiKey}:{ApiSecret}")),
                Convert.ToString(request.Headers.Authorization?.Parameter));
            return Task.FromResult(JsonResponse(
                HttpStatusCode.OK,
                $$"""{"resources":[{"public_id":"{{publicId}}","version":{{version}},"bytes":{{bytes}},"format":"webp","secure_url":"https://res.cloudinary.com/test-cloud/image/upload/v{{version}}/{{publicId}}.webp"}]}"""));
        });
        using var httpClient = new HttpClient(handler);
        var storage = CreateStorage(httpClient);

        var upload = storage.CreateUploadSignature(publicId);
        var expectedUploadSignature = Sign(
            $"overwrite=false&public_id={publicId}&timestamp={upload.Timestamp}&upload_preset=listing-preset");
        Assert.Equal(expectedUploadSignature, upload.Signature);
        Assert.Equal("https://api.cloudinary.com/v1_1/test-cloud/image/upload", upload.UploadUrl);
        Assert.Equal(10 * 1024 * 1024, upload.MaximumBytes);
        Assert.Equal(["jpg", "jpeg", "png", "webp"], upload.AllowedFormats);

        var verified = await storage.VerifyUploadedImageAsync(
            publicId,
            version,
            Sign($"public_id={publicId}&version={version}"),
            "webp",
            bytes,
            CancellationToken.None);

        Assert.Equal(publicId, verified.PublicId);
        Assert.StartsWith("https://res.cloudinary.com/", verified.Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_client_metadata_that_does_not_match_cloudinary_asset()
    {
        const string publicId = "iswap/listings/listing/image";
        const long version = 1730000000;
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(JsonResponse(
                HttpStatusCode.OK,
                $$"""{"resources":[{"public_id":"{{publicId}}","version":{{version}},"bytes":2048,"format":"png","secure_url":"https://res.cloudinary.com/test-cloud/image/upload/v{{version}}/{{publicId}}.png"}]}""")));
        using var httpClient = new HttpClient(handler);
        var storage = CreateStorage(httpClient);

        await Assert.ThrowsAsync<InvalidUploadedImageException>(() =>
            storage.VerifyUploadedImageAsync(
                publicId,
                version,
                Sign($"public_id={publicId}&version={version}"),
                "png",
                1024,
                CancellationToken.None));

        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task Rejects_invalid_upload_signature_without_contacting_cloudinary()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("The handler should not be called."));
        using var httpClient = new HttpClient(handler);
        var storage = CreateStorage(httpClient);

        await Assert.ThrowsAsync<InvalidUploadedImageException>(() =>
            storage.VerifyUploadedImageAsync(
                "iswap/listings/listing/image",
                1730000000,
                "invalid",
                "webp",
                1024,
                CancellationToken.None));

        Assert.Equal(0, handler.RequestCount);
    }

    private static CloudinaryListingImageStorage CreateStorage(HttpClient httpClient)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CLOUDINARY_CLOUD_NAME"] = "test-cloud",
                ["CLOUDINARY_API_KEY"] = ApiKey,
                ["CLOUDINARY_API_SECRET"] = ApiSecret,
                ["CLOUDINARY_LISTING_UPLOAD_PRESET"] = "listing-preset"
            })
            .Build();
        return new CloudinaryListingImageStorage(httpClient, configuration);
    }

    private static string Sign(string parameters) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(parameters + ApiSecret)))
            .ToLowerInvariant();

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json) =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            return send(request, cancellationToken);
        }
    }
}
