using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ISwaps.Application.Abstractions.Listings;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;

namespace ISwaps.Infrastructure.Listings;

public sealed class CloudinaryListingImageStorage(
    HttpClient httpClient,
    IConfiguration configuration) : IListingImageStorage
{
    private const long MaximumImageBytes = 10 * 1024 * 1024;
    private static readonly string[] AllowedFormats = ["jpg", "jpeg", "png", "webp"];
    private readonly HttpClient _httpClient = httpClient;
    private readonly string _cloudName = configuration["CLOUDINARY_CLOUD_NAME"] ?? string.Empty;
    private readonly string _apiKey = configuration["CLOUDINARY_API_KEY"] ?? string.Empty;
    private readonly string _apiSecret = configuration["CLOUDINARY_API_SECRET"] ?? string.Empty;
    private readonly string _uploadPreset = configuration["CLOUDINARY_LISTING_UPLOAD_PRESET"] ?? string.Empty;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_cloudName)
        && !string.IsNullOrWhiteSpace(_apiKey)
        && !string.IsNullOrWhiteSpace(_apiSecret)
        && !string.IsNullOrWhiteSpace(_uploadPreset);

    public ImageUploadSignature CreateUploadSignature(string publicId)
    {
        EnsureConfigured();
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["overwrite"] = "false",
            ["public_id"] = publicId,
            ["timestamp"] = timestamp.ToString(CultureInfo.InvariantCulture),
            ["upload_preset"] = _uploadPreset
        };
        var signature = Sign(parameters);
        var uploadUrl = $"https://api.cloudinary.com/v1_1/{Uri.EscapeDataString(_cloudName)}/image/upload";

        return new ImageUploadSignature(
            _cloudName,
            _apiKey,
            uploadUrl,
            timestamp,
            publicId,
            signature,
            _uploadPreset,
            AllowedFormats,
            MaximumImageBytes);
    }

    public async Task<UploadedListingImage> VerifyUploadedImageAsync(
        string publicId,
        long version,
        string uploadSignature,
        string format,
        long bytes,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();
        if (version <= 0
            || !AllowedFormats.Contains(format, StringComparer.OrdinalIgnoreCase)
            || bytes is <= 0 or > MaximumImageBytes
            || !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(SignAssetResponse(publicId, version)),
                Encoding.ASCII.GetBytes(uploadSignature.ToLowerInvariant())))
        {
            throw new InvalidUploadedImageException(
                "The uploaded asset signature, format, or size is invalid.");
        }

        var resource = await GetResourceAsync(publicId, cancellationToken);
        if (resource.PublicId != publicId
            || resource.Version != version
            || resource.Bytes != bytes
            || !string.Equals(resource.Format, format, StringComparison.OrdinalIgnoreCase)
            || resource.Bytes is <= 0 or > MaximumImageBytes
            || !AllowedFormats.Contains(resource.Format, StringComparer.OrdinalIgnoreCase)
            || !Uri.TryCreate(resource.SecureUrl, UriKind.Absolute, out var secureUrl)
            || secureUrl.Scheme != Uri.UriSchemeHttps
            || !string.Equals(secureUrl.Host, "res.cloudinary.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidUploadedImageException(
                "Cloudinary did not confirm a supported image with the expected size and signature.");
        }

        return new UploadedListingImage(resource.PublicId, secureUrl.AbsoluteUri);
    }

    public async Task DeleteAsync(string publicId, CancellationToken cancellationToken)
    {
        EnsureConfigured();
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["invalidate"] = "true",
            ["public_id"] = publicId,
            ["timestamp"] = timestamp.ToString(CultureInfo.InvariantCulture)
        };
        parameters["signature"] = Sign(parameters);
        parameters["api_key"] = _apiKey;

        using var content = new FormUrlEncodedContent(parameters);
        using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://api.cloudinary.com/v1_1/{Uri.EscapeDataString(_cloudName)}/image/destroy")
        {
            Content = content
        };
        using var response = await SendAsync(request, cancellationToken);
        using var payload = await ReadJsonAsync(response, cancellationToken);
        var result = payload.RootElement.ValueKind == JsonValueKind.Object
            && payload.RootElement.TryGetProperty("result", out var resultElement)
            && resultElement.ValueKind == JsonValueKind.String
                ? resultElement.GetString()
                : null;
        if (!response.IsSuccessStatusCode || result is not ("ok" or "not found"))
        {
            throw new ImageStorageUnavailableException(
                "Cloudinary did not confirm deletion of the listing image.");
        }
    }

    private async Task<CloudinaryResource> GetResourceAsync(
        string publicId,
        CancellationToken cancellationToken)
    {
        var url = QueryHelpers.AddQueryString(
            $"https://api.cloudinary.com/v1_1/{Uri.EscapeDataString(_cloudName)}/resources/image/upload",
            new Dictionary<string, string?>
            {
                ["public_ids[]"] = publicId,
                ["max_results"] = "1"
            });
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_apiKey}:{_apiSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        using var response = await SendAsync(request, cancellationToken);
        using var payload = await ReadJsonAsync(response, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new ImageStorageUnavailableException(
                "Cloudinary could not verify the uploaded listing image.");
        }

        if (payload.RootElement.ValueKind != JsonValueKind.Object
            || !payload.RootElement.TryGetProperty("resources", out var resources)
            || resources.ValueKind != JsonValueKind.Array
            || resources.GetArrayLength() != 1)
        {
            throw new InvalidUploadedImageException("Cloudinary did not find the uploaded image.");
        }

        var resource = resources[0];
        if (resource.ValueKind != JsonValueKind.Object
            || !resource.TryGetProperty("public_id", out var publicIdElement)
            || publicIdElement.ValueKind != JsonValueKind.String
            || !resource.TryGetProperty("version", out var versionElement)
            || !versionElement.TryGetInt64(out var version)
            || !resource.TryGetProperty("bytes", out var bytesElement)
            || !bytesElement.TryGetInt64(out var bytes)
            || !resource.TryGetProperty("format", out var formatElement)
            || formatElement.ValueKind != JsonValueKind.String
            || !resource.TryGetProperty("secure_url", out var secureUrlElement)
            || secureUrlElement.ValueKind != JsonValueKind.String)
        {
            throw new ImageStorageUnavailableException(
                "Cloudinary returned incomplete metadata for the uploaded listing image.");
        }

        return new CloudinaryResource(
            publicIdElement.GetString() ?? string.Empty,
            version,
            bytes,
            formatElement.GetString() ?? string.Empty,
            secureUrlElement.GetString() ?? string.Empty);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new ImageStorageUnavailableException(
                "Cloudinary could not be reached to process the listing image.",
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ImageStorageUnavailableException(
                "Cloudinary timed out while processing the listing image.",
                exception);
        }
    }

    private static async Task<JsonDocument> ReadJsonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonDocument.Parse(content);
        }
        catch (JsonException exception)
        {
            throw new ImageStorageUnavailableException(
                "Cloudinary returned an unreadable response while processing the listing image.",
                exception);
        }
    }

    private string SignAssetResponse(string publicId, long version) =>
        Sign(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["public_id"] = publicId,
            ["version"] = version.ToString(CultureInfo.InvariantCulture)
        });

    private string Sign(IEnumerable<KeyValuePair<string, string>> parameters)
    {
        var values = string.Join("&", parameters.Select(parameter =>
            $"{parameter.Key}={parameter.Value}"));
        var digest = SHA1.HashData(Encoding.UTF8.GetBytes(values + _apiSecret));
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    private void EnsureConfigured()
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException(
                "Cloudinary image storage requires CLOUDINARY_CLOUD_NAME, CLOUDINARY_API_KEY, CLOUDINARY_API_SECRET, and CLOUDINARY_LISTING_UPLOAD_PRESET.");
        }
    }

    private sealed record CloudinaryResource(
        string PublicId,
        long Version,
        long Bytes,
        string Format,
        string SecureUrl);
}
