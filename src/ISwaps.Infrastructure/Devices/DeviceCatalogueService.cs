using System.Globalization;
using System.Text;
using ISwaps.Application.Abstractions.Devices;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ISwaps.Infrastructure.Devices;

public sealed class DeviceCatalogueService(AppDbContext dbContext) : IDeviceCatalogueService
{
    private readonly AppDbContext _dbContext = dbContext;

    public async Task<CatalogueResult<CataloguePage<DeviceBrandItem>>> GetBrandsAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return InvalidPage<CataloguePage<DeviceBrandItem>>();
        }

        var brands = _dbContext.DeviceBrands.AsNoTracking().Where(brand => brand.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            brands = brands.Where(brand => brand.Name.ToLower().Contains(term));
        }

        var totalCount = await brands.CountAsync(cancellationToken);
        var items = await brands
            .OrderBy(brand => brand.Name)
            .ThenBy(brand => brand.Id)
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .Select(brand => new DeviceBrandItem(brand.Id, brand.Name, brand.Slug, brand.IsActive))
            .ToArrayAsync(cancellationToken);

        return CatalogueResult<CataloguePage<DeviceBrandItem>>.Success(
            new CataloguePage<DeviceBrandItem>(items, page, pageSize, totalCount));
    }

    public async Task<CatalogueResult<CataloguePage<DeviceBrandItem>>> GetAdminBrandsAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return InvalidPage<CataloguePage<DeviceBrandItem>>();
        }

        var brands = _dbContext.DeviceBrands.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            brands = brands.Where(brand => brand.Name.ToLower().Contains(term));
        }

        var totalCount = await brands.CountAsync(cancellationToken);
        var items = await brands
            .OrderBy(brand => brand.Name)
            .ThenBy(brand => brand.Id)
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .Select(brand => new DeviceBrandItem(brand.Id, brand.Name, brand.Slug, brand.IsActive))
            .ToArrayAsync(cancellationToken);

        return CatalogueResult<CataloguePage<DeviceBrandItem>>.Success(
            new CataloguePage<DeviceBrandItem>(items, page, pageSize, totalCount));
    }

    public async Task<CatalogueResult<DeviceBrandItem>> GetBrandAsync(
        Guid brandId,
        CancellationToken cancellationToken)
    {
        var brand = await _dbContext.DeviceBrands
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == brandId, cancellationToken);

        return brand is null
            ? CatalogueResult<DeviceBrandItem>.Failure(CatalogueOperationStatus.NotFound)
            : CatalogueResult<DeviceBrandItem>.Success(ToItem(brand));
    }

    public async Task<CatalogueResult<CataloguePage<DeviceModelItem>>> GetModelsAsync(
        Guid? brandId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return InvalidPage<CataloguePage<DeviceModelItem>>();
        }

        var models = from model in _dbContext.DeviceModels.AsNoTracking()
                     join brand in _dbContext.DeviceBrands.AsNoTracking()
                         on model.BrandId equals brand.Id
                     where brand.IsActive
                     select new { Model = model, Brand = brand };

        if (brandId.HasValue)
        {
            models = models.Where(item => item.Model.BrandId == brandId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            models = models.Where(item => item.Model.Name.ToLower().Contains(term));
        }

        var totalCount = await models.CountAsync(cancellationToken);
        var rows = await models
            .OrderBy(item => item.Brand.Name)
            .ThenBy(item => item.Model.Name)
            .ThenBy(item => item.Model.Id)
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .Select(item => new
            {
                item.Model.Id,
                item.Model.BrandId,
                BrandName = item.Brand.Name,
                item.Model.Name,
                item.Model.Slug,
                item.Model.Specifications
            })
            .ToArrayAsync(cancellationToken);

        var items = rows.Select(row => new DeviceModelItem(
            row.Id,
            row.BrandId,
            row.BrandName,
            row.Name,
            row.Slug,
            new Dictionary<string, string>(row.Specifications))).ToArray();

        return CatalogueResult<CataloguePage<DeviceModelItem>>.Success(
            new CataloguePage<DeviceModelItem>(items, page, pageSize, totalCount));
    }

    public async Task<CatalogueResult<DeviceModelItem>> GetModelAsync(
        Guid modelId,
        CancellationToken cancellationToken)
    {
        var item = await (from model in _dbContext.DeviceModels.AsNoTracking()
                          join brand in _dbContext.DeviceBrands.AsNoTracking()
                              on model.BrandId equals brand.Id
                          where model.Id == modelId && brand.IsActive
                          select new DeviceModelItem(
                              model.Id,
                              model.BrandId,
                              brand.Name,
                              model.Name,
                              model.Slug,
                              model.Specifications))
            .SingleOrDefaultAsync(cancellationToken);

        return item is null
            ? CatalogueResult<DeviceModelItem>.Failure(CatalogueOperationStatus.NotFound)
            : CatalogueResult<DeviceModelItem>.Success(item with
            {
                Specifications = new Dictionary<string, string>(item.Specifications)
            });
    }

    public async Task<CatalogueResult<CataloguePage<DeviceModelItem>>> GetAdminModelsAsync(
        Guid? brandId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return InvalidPage<CataloguePage<DeviceModelItem>>();
        }

        var models = from model in _dbContext.DeviceModels.AsNoTracking()
                     join brand in _dbContext.DeviceBrands.AsNoTracking()
                         on model.BrandId equals brand.Id
                     select new { Model = model, Brand = brand };

        if (brandId.HasValue)
        {
            models = models.Where(item => item.Model.BrandId == brandId.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            models = models.Where(item => item.Model.Name.ToLower().Contains(term));
        }

        var totalCount = await models.CountAsync(cancellationToken);
        var rows = await models
            .OrderBy(item => item.Brand.Name)
            .ThenBy(item => item.Model.Name)
            .ThenBy(item => item.Model.Id)
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .Select(item => new
            {
                item.Model.Id,
                item.Model.BrandId,
                BrandName = item.Brand.Name,
                item.Model.Name,
                item.Model.Slug,
                item.Model.Specifications
            })
            .ToArrayAsync(cancellationToken);

        var items = rows.Select(row => new DeviceModelItem(
            row.Id,
            row.BrandId,
            row.BrandName,
            row.Name,
            row.Slug,
            new Dictionary<string, string>(row.Specifications))).ToArray();

        return CatalogueResult<CataloguePage<DeviceModelItem>>.Success(
            new CataloguePage<DeviceModelItem>(items, page, pageSize, totalCount));
    }

    public async Task<CatalogueResult<DeviceModelItem>> GetAdminModelAsync(
        Guid modelId,
        CancellationToken cancellationToken)
    {
        var item = await (from model in _dbContext.DeviceModels.AsNoTracking()
                          join brand in _dbContext.DeviceBrands.AsNoTracking()
                              on model.BrandId equals brand.Id
                          where model.Id == modelId
                          select new DeviceModelItem(
                              model.Id,
                              model.BrandId,
                              brand.Name,
                              model.Name,
                              model.Slug,
                              model.Specifications))
            .SingleOrDefaultAsync(cancellationToken);

        return item is null
            ? CatalogueResult<DeviceModelItem>.Failure(CatalogueOperationStatus.NotFound)
            : CatalogueResult<DeviceModelItem>.Success(item with
            {
                Specifications = new Dictionary<string, string>(item.Specifications)
            });
    }

    public async Task<CatalogueResult<DeviceBrandItem>> CreateBrandAsync(
        string name,
        CancellationToken cancellationToken)
    {
        var slug = CreateSlug(name);
        if (string.IsNullOrWhiteSpace(slug))
        {
            return InvalidInput<DeviceBrandItem>("InvalidBrandName", "Brand name must contain letters or numbers.");
        }

        var brand = new DeviceBrand(name, slug);
        _dbContext.DeviceBrands.Add(brand);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogueResult<DeviceBrandItem>.Success(ToItem(brand));
        }
        catch (DbUpdateException exception) when (IsPostgresError(exception, PostgresErrorCodes.UniqueViolation))
        {
            return Duplicate<DeviceBrandItem>("A brand with this name already exists.");
        }
    }

    public async Task<CatalogueResult<DeviceBrandItem>> UpdateBrandAsync(
        Guid brandId,
        string name,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var brand = await _dbContext.DeviceBrands
            .SingleOrDefaultAsync(candidate => candidate.Id == brandId, cancellationToken);
        if (brand is null)
        {
            return CatalogueResult<DeviceBrandItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        var slug = CreateSlug(name);
        if (string.IsNullOrWhiteSpace(slug))
        {
            return InvalidInput<DeviceBrandItem>("InvalidBrandName", "Brand name must contain letters or numbers.");
        }

        brand.Update(name, slug, isActive);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogueResult<DeviceBrandItem>.Success(ToItem(brand));
        }
        catch (DbUpdateException exception) when (IsPostgresError(exception, PostgresErrorCodes.UniqueViolation))
        {
            return Duplicate<DeviceBrandItem>("A brand with this name already exists.");
        }
    }

    public async Task<CatalogueResult<bool>> DeleteBrandAsync(
        Guid brandId,
        CancellationToken cancellationToken)
    {
        var brand = await _dbContext.DeviceBrands
            .SingleOrDefaultAsync(candidate => candidate.Id == brandId, cancellationToken);
        if (brand is null)
        {
            return CatalogueResult<bool>.Failure(CatalogueOperationStatus.NotFound);
        }

        _dbContext.DeviceBrands.Remove(brand);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogueResult<bool>.Success(true);
        }
        catch (DbUpdateException exception) when (IsPostgresError(exception, PostgresErrorCodes.ForeignKeyViolation))
        {
            return Duplicate<bool>("The brand is referenced by catalogue models or device records and cannot be deleted.");
        }
    }

    public async Task<CatalogueResult<DeviceModelItem>> CreateModelAsync(
        Guid brandId,
        string name,
        IReadOnlyDictionary<string, string> specifications,
        CancellationToken cancellationToken)
    {
        var brand = await _dbContext.DeviceBrands
            .SingleOrDefaultAsync(candidate => candidate.Id == brandId, cancellationToken);
        if (brand is null)
        {
            return CatalogueResult<DeviceModelItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        if (!AreSpecificationsValid(specifications))
        {
            return InvalidSpecifications<DeviceModelItem>();
        }

        var slug = CreateSlug(name);
        if (string.IsNullOrWhiteSpace(slug))
        {
            return InvalidInput<DeviceModelItem>("InvalidModelName", "Model name must contain letters or numbers.");
        }

        var model = new DeviceModel(brandId, name, slug, specifications);
        _dbContext.DeviceModels.Add(model);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogueResult<DeviceModelItem>.Success(ToItem(model, brand.Name));
        }
        catch (DbUpdateException exception) when (IsPostgresError(exception, PostgresErrorCodes.UniqueViolation))
        {
            return Duplicate<DeviceModelItem>("A model with this name already exists for the selected brand.");
        }
    }

    public async Task<CatalogueResult<DeviceModelItem>> UpdateModelAsync(
        Guid modelId,
        Guid brandId,
        string name,
        IReadOnlyDictionary<string, string> specifications,
        CancellationToken cancellationToken)
    {
        var model = await _dbContext.DeviceModels
            .SingleOrDefaultAsync(candidate => candidate.Id == modelId, cancellationToken);
        if (model is null)
        {
            return CatalogueResult<DeviceModelItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        var brand = await _dbContext.DeviceBrands
            .SingleOrDefaultAsync(candidate => candidate.Id == brandId, cancellationToken);
        if (brand is null)
        {
            return CatalogueResult<DeviceModelItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        if (!AreSpecificationsValid(specifications))
        {
            return InvalidSpecifications<DeviceModelItem>();
        }

        var slug = CreateSlug(name);
        if (string.IsNullOrWhiteSpace(slug))
        {
            return InvalidInput<DeviceModelItem>("InvalidModelName", "Model name must contain letters or numbers.");
        }

        model.Update(brandId, name, slug, specifications);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogueResult<DeviceModelItem>.Success(ToItem(model, brand.Name));
        }
        catch (DbUpdateException exception) when (IsPostgresError(exception, PostgresErrorCodes.UniqueViolation))
        {
            return Duplicate<DeviceModelItem>("A model with this name already exists for the selected brand.");
        }
        catch (DbUpdateException exception) when (IsPostgresError(exception, PostgresErrorCodes.ForeignKeyViolation))
        {
            return Duplicate<DeviceModelItem>("The model is referenced by existing device records and cannot be moved to another brand.");
        }
    }

    public async Task<CatalogueResult<bool>> DeleteModelAsync(
        Guid modelId,
        CancellationToken cancellationToken)
    {
        var model = await _dbContext.DeviceModels
            .SingleOrDefaultAsync(candidate => candidate.Id == modelId, cancellationToken);
        if (model is null)
        {
            return CatalogueResult<bool>.Failure(CatalogueOperationStatus.NotFound);
        }

        _dbContext.DeviceModels.Remove(model);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogueResult<bool>.Success(true);
        }
        catch (DbUpdateException exception) when (IsPostgresError(exception, PostgresErrorCodes.ForeignKeyViolation))
        {
            return Duplicate<bool>("The model is referenced by listings, swap preferences, or suggestions and cannot be deleted.");
        }
    }

    public async Task<CatalogueResult<DeviceModelSuggestionItem>> SuggestModelAsync(
        Guid brandId,
        Guid suggestedByUserId,
        string modelName,
        CancellationToken cancellationToken)
    {
        var brand = await _dbContext.DeviceBrands
            .SingleOrDefaultAsync(candidate => candidate.Id == brandId && candidate.IsActive, cancellationToken);
        if (brand is null)
        {
            return CatalogueResult<DeviceModelSuggestionItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        if (string.IsNullOrWhiteSpace(CreateSlug(modelName)))
        {
            return InvalidInput<DeviceModelSuggestionItem>(
                "InvalidModelName",
                "Model name must contain letters or numbers.");
        }

        var suggestion = new DeviceModelSuggestion(brandId, suggestedByUserId, modelName);
        _dbContext.DeviceModelSuggestions.Add(suggestion);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return CatalogueResult<DeviceModelSuggestionItem>.Success(ToItem(suggestion, brand.Name));
    }

    public async Task<CatalogueResult<DeviceModelSuggestionItem>> GetSuggestionAsync(
        Guid suggestionId,
        Guid suggestedByUserId,
        CancellationToken cancellationToken)
    {
        var item = await (from suggestion in _dbContext.DeviceModelSuggestions.AsNoTracking()
                          join brand in _dbContext.DeviceBrands.AsNoTracking()
                              on suggestion.BrandId equals brand.Id
                          where suggestion.Id == suggestionId
                              && suggestion.SuggestedByUserId == suggestedByUserId
                          select new DeviceModelSuggestionItem(
                              suggestion.Id,
                              suggestion.BrandId,
                              brand.Name,
                              suggestion.ModelName,
                              suggestion.SuggestedByUserId,
                              suggestion.Status,
                              suggestion.ReviewedByUserId,
                              suggestion.DeviceModelId,
                              suggestion.CreatedAt,
                              suggestion.ReviewedAt))
            .SingleOrDefaultAsync(cancellationToken);

        return item is null
            ? CatalogueResult<DeviceModelSuggestionItem>.Failure(CatalogueOperationStatus.NotFound)
            : CatalogueResult<DeviceModelSuggestionItem>.Success(item);
    }

    public async Task<CatalogueResult<CataloguePage<DeviceModelSuggestionItem>>> GetSuggestionsAsync(
        DeviceModelSuggestionStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!IsValidPage(page, pageSize))
        {
            return InvalidPage<CataloguePage<DeviceModelSuggestionItem>>();
        }

        var suggestions = from suggestion in _dbContext.DeviceModelSuggestions.AsNoTracking()
                          join brand in _dbContext.DeviceBrands.AsNoTracking()
                              on suggestion.BrandId equals brand.Id
                          select new { Suggestion = suggestion, BrandName = brand.Name };

        if (status.HasValue)
        {
            suggestions = suggestions.Where(item => item.Suggestion.Status == status.Value);
        }

        var totalCount = await suggestions.CountAsync(cancellationToken);
        var items = await suggestions
            .OrderBy(item => item.Suggestion.Status)
            .ThenBy(item => item.Suggestion.CreatedAt)
            .ThenBy(item => item.Suggestion.Id)
            .Skip((int)((long)(page - 1) * pageSize))
            .Take(pageSize)
            .Select(item => new DeviceModelSuggestionItem(
                item.Suggestion.Id,
                item.Suggestion.BrandId,
                item.BrandName,
                item.Suggestion.ModelName,
                item.Suggestion.SuggestedByUserId,
                item.Suggestion.Status,
                item.Suggestion.ReviewedByUserId,
                item.Suggestion.DeviceModelId,
                item.Suggestion.CreatedAt,
                item.Suggestion.ReviewedAt))
            .ToArrayAsync(cancellationToken);

        return CatalogueResult<CataloguePage<DeviceModelSuggestionItem>>.Success(
            new CataloguePage<DeviceModelSuggestionItem>(items, page, pageSize, totalCount));
    }

    public async Task<CatalogueResult<DeviceModelSuggestionItem>> ApproveSuggestionAsync(
        Guid suggestionId,
        Guid administratorId,
        CancellationToken cancellationToken)
    {
        var suggestion = await _dbContext.DeviceModelSuggestions
            .SingleOrDefaultAsync(candidate => candidate.Id == suggestionId, cancellationToken);
        if (suggestion is null)
        {
            return CatalogueResult<DeviceModelSuggestionItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        if (suggestion.Status != DeviceModelSuggestionStatus.Pending)
        {
            return Duplicate<DeviceModelSuggestionItem>("Only pending suggestions can be reviewed.");
        }

        var brand = await _dbContext.DeviceBrands
            .SingleOrDefaultAsync(candidate => candidate.Id == suggestion.BrandId, cancellationToken);
        if (brand is null)
        {
            return CatalogueResult<DeviceModelSuggestionItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        var slug = CreateSlug(suggestion.ModelName);
        var model = await _dbContext.DeviceModels
            .SingleOrDefaultAsync(candidate => candidate.BrandId == suggestion.BrandId
                && candidate.Slug == slug, cancellationToken);
        if (model is null)
        {
            model = new DeviceModel(suggestion.BrandId, suggestion.ModelName, slug);
            _dbContext.DeviceModels.Add(model);
        }

        suggestion.Approve(administratorId, model.Id);
        _dbContext.AdminAuditLogs.Add(new AdminAuditLog(
            administratorId,
            "DeviceSuggestionApproved",
            "DeviceModelSuggestion",
            suggestion.Id,
            "Administrator approved the device model suggestion."));
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
            return CatalogueResult<DeviceModelSuggestionItem>.Success(ToItem(suggestion, brand.Name));
        }
        catch (DbUpdateException exception) when (IsPostgresError(exception, PostgresErrorCodes.UniqueViolation))
        {
            return Duplicate<DeviceModelSuggestionItem>("An identical catalogue model was added concurrently. Retry the review.");
        }
    }

    public async Task<CatalogueResult<DeviceModelSuggestionItem>> RejectSuggestionAsync(
        Guid suggestionId,
        Guid administratorId,
        CancellationToken cancellationToken)
    {
        var suggestion = await _dbContext.DeviceModelSuggestions
            .SingleOrDefaultAsync(candidate => candidate.Id == suggestionId, cancellationToken);
        if (suggestion is null)
        {
            return CatalogueResult<DeviceModelSuggestionItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        if (suggestion.Status != DeviceModelSuggestionStatus.Pending)
        {
            return Duplicate<DeviceModelSuggestionItem>("Only pending suggestions can be reviewed.");
        }

        var brandName = await _dbContext.DeviceBrands
            .Where(brand => brand.Id == suggestion.BrandId)
            .Select(brand => brand.Name)
            .SingleOrDefaultAsync(cancellationToken);
        if (brandName is null)
        {
            return CatalogueResult<DeviceModelSuggestionItem>.Failure(CatalogueOperationStatus.NotFound);
        }

        suggestion.Reject(administratorId);
        _dbContext.AdminAuditLogs.Add(new AdminAuditLog(
            administratorId,
            "DeviceSuggestionRejected",
            "DeviceModelSuggestion",
            suggestion.Id,
            "Administrator rejected the device model suggestion."));
        await _dbContext.SaveChangesAsync(cancellationToken);
        return CatalogueResult<DeviceModelSuggestionItem>.Success(ToItem(suggestion, brandName));
    }

    private static DeviceBrandItem ToItem(DeviceBrand brand) =>
        new(brand.Id, brand.Name, brand.Slug, brand.IsActive);

    private static DeviceModelItem ToItem(DeviceModel model, string brandName) =>
        new(
            model.Id,
            model.BrandId,
            brandName,
            model.Name,
            model.Slug,
            new Dictionary<string, string>(model.Specifications));

    private static DeviceModelSuggestionItem ToItem(DeviceModelSuggestion suggestion, string brandName) =>
        new(
            suggestion.Id,
            suggestion.BrandId,
            brandName,
            suggestion.ModelName,
            suggestion.SuggestedByUserId,
            suggestion.Status,
            suggestion.ReviewedByUserId,
            suggestion.DeviceModelId,
            suggestion.CreatedAt,
            suggestion.ReviewedAt);

    private static string CreateSlug(string value)
    {
        var normalized = value.Trim().Normalize(NormalizationForm.FormD);
        var slug = new StringBuilder(normalized.Length);
        var needsSeparator = false;
        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                if (needsSeparator && slug.Length > 0)
                {
                    slug.Append('-');
                }

                slug.Append(char.ToLowerInvariant(character));
                needsSeparator = false;
            }
            else
            {
                needsSeparator = true;
            }
        }

        return slug.ToString().Normalize(NormalizationForm.FormC);
    }

    private static bool IsValidPage(int page, int pageSize) =>
        page > 0
        && pageSize is >= 1 and <= 100
        && (long)(page - 1) * pageSize <= int.MaxValue;

    private static bool AreSpecificationsValid(IReadOnlyDictionary<string, string>? specifications) =>
        specifications is not null
        && specifications.Count <= 30
        && specifications.All(pair =>
            !string.IsNullOrWhiteSpace(pair.Key)
            && pair.Key.Trim().Length <= 50
            && pair.Value is not null
            && pair.Value.Length <= 500);

    private static CatalogueResult<T> InvalidSpecifications<T>() =>
        InvalidInput<T>(
            "InvalidSpecifications",
            "A model may have at most 30 specifications; keys must be 1-50 characters and values at most 500 characters.");

    private static CatalogueResult<T> InvalidPage<T>() =>
        InvalidInput<T>("InvalidPagination", "Page must be positive and page size must be between 1 and 100.");

    private static CatalogueResult<T> InvalidInput<T>(string code, string description) =>
        CatalogueResult<T>.Failure(CatalogueOperationStatus.InvalidInput, [new CatalogueError(code, description)]);

    private static CatalogueResult<T> Duplicate<T>(string description) =>
        CatalogueResult<T>.Failure(CatalogueOperationStatus.Conflict, [new CatalogueError("CatalogueConflict", description)]);

    private static bool IsPostgresError(DbUpdateException exception, string sqlState) =>
        exception.GetBaseException() is PostgresException postgresException
        && postgresException.SqlState == sqlState;
}
