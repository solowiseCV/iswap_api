using ISwaps.Application.Abstractions.Listings;

namespace ISwaps.API.Contracts;

internal static class ListingContractMapper
{
    public static ListingResponse ToResponse(ListingItem item) =>
        new(
            item.Id,
            item.OwnerId,
            item.DeviceModelId,
            item.BrandName,
            item.ModelName,
            item.Intent,
            item.Condition,
            item.Storage,
            item.Colour,
            item.NetworkStatus,
            item.BatteryHealthPercentage,
            item.AskingPriceKobo,
            item.Description,
            item.State,
            item.City,
            item.Status,
            item.CreatedAt,
            item.PublishedAt,
            item.ExpiresAt,
            item.Images.Select(image =>
                new ListingImageResponse(image.Id, image.ImageUrl, image.DisplayOrder)).ToArray(),
            item.SwapPreferences.Select(preference =>
                new ListingPreferenceResponse(
                    preference.Id,
                    preference.DesiredBrandId,
                    preference.DesiredModelId,
                    preference.StoragePreference,
                    preference.MinimumCondition,
                    preference.MaximumAmountOwnerWillAddKobo,
                    preference.AmountOwnerExpectsToReceiveKobo,
                    preference.Notes)).ToArray(),
            item.ConditionDisclosure);

    public static ListingPageResponse<ListingResponse> ToResponse(ListingPage<ListingItem> page) =>
        new(page.Items.Select(ToResponse).ToArray(), page.Page, page.PageSize, page.TotalCount);

    public static ListingImageUploadSignatureResponse ToResponse(ImageUploadSignature signature) =>
        new(
            signature.CloudName,
            signature.ApiKey,
            signature.UploadUrl,
            signature.Timestamp,
            signature.PublicId,
            signature.Signature,
            signature.UploadPreset,
            signature.AllowedFormats,
            signature.MaximumBytes);
}
