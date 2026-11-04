using ISwaps.Domain.Enums;

namespace ISwaps.Application.Abstractions.Devices;

public enum CatalogueOperationStatus
{
    Succeeded,
    InvalidInput,
    NotFound,
    Conflict
}

public sealed record CatalogueError(string Code, string Description);

public sealed record CatalogueResult<T>(
    CatalogueOperationStatus Status,
    T? Value = default,
    IReadOnlyList<CatalogueError>? Errors = null)
{
    public static CatalogueResult<T> Success(T value) =>
        new(CatalogueOperationStatus.Succeeded, value);

    public static CatalogueResult<T> Failure(
        CatalogueOperationStatus status,
        IReadOnlyList<CatalogueError>? errors = null) =>
        new(status, Errors: errors);
}

public sealed record CataloguePage<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record DeviceBrandItem(Guid Id, string Name, string Slug, bool IsActive);

public sealed record DeviceModelItem(
    Guid Id,
    Guid BrandId,
    string BrandName,
    string Name,
    string Slug,
    IReadOnlyDictionary<string, string> Specifications);

public sealed record DeviceModelSuggestionItem(
    Guid Id,
    Guid BrandId,
    string BrandName,
    string ModelName,
    Guid SuggestedByUserId,
    DeviceModelSuggestionStatus Status,
    Guid? ReviewedByUserId,
    Guid? DeviceModelId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt);

