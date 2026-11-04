using ISwaps.Domain.Enums;

namespace ISwaps.Application.Abstractions.Devices;

public interface IDeviceCatalogueService
{
    Task<CatalogueResult<CataloguePage<DeviceBrandItem>>> GetBrandsAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<CatalogueResult<CataloguePage<DeviceBrandItem>>> GetAdminBrandsAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceBrandItem>> GetBrandAsync(
        Guid brandId,
        CancellationToken cancellationToken);

    Task<CatalogueResult<CataloguePage<DeviceModelItem>>> GetModelsAsync(
        Guid? brandId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceModelItem>> GetModelAsync(
        Guid modelId,
        CancellationToken cancellationToken);

    Task<CatalogueResult<CataloguePage<DeviceModelItem>>> GetAdminModelsAsync(
        Guid? brandId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceModelItem>> GetAdminModelAsync(
        Guid modelId,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceBrandItem>> CreateBrandAsync(
        string name,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceBrandItem>> UpdateBrandAsync(
        Guid brandId,
        string name,
        bool isActive,
        CancellationToken cancellationToken);

    Task<CatalogueResult<bool>> DeleteBrandAsync(
        Guid brandId,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceModelItem>> CreateModelAsync(
        Guid brandId,
        string name,
        IReadOnlyDictionary<string, string> specifications,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceModelItem>> UpdateModelAsync(
        Guid modelId,
        Guid brandId,
        string name,
        IReadOnlyDictionary<string, string> specifications,
        CancellationToken cancellationToken);

    Task<CatalogueResult<bool>> DeleteModelAsync(
        Guid modelId,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceModelSuggestionItem>> SuggestModelAsync(
        Guid brandId,
        Guid suggestedByUserId,
        string modelName,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceModelSuggestionItem>> GetSuggestionAsync(
        Guid suggestionId,
        Guid suggestedByUserId,
        CancellationToken cancellationToken);

    Task<CatalogueResult<CataloguePage<DeviceModelSuggestionItem>>> GetSuggestionsAsync(
        DeviceModelSuggestionStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceModelSuggestionItem>> ApproveSuggestionAsync(
        Guid suggestionId,
        Guid administratorId,
        CancellationToken cancellationToken);

    Task<CatalogueResult<DeviceModelSuggestionItem>> RejectSuggestionAsync(
        Guid suggestionId,
        Guid administratorId,
        CancellationToken cancellationToken);
}
