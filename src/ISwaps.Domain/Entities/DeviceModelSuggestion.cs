using ISwaps.Domain.Common;
using ISwaps.Domain.Enums;

namespace ISwaps.Domain.Entities;

public sealed class DeviceModelSuggestion : Entity
{
    private DeviceModelSuggestion()
    {
    }

    public DeviceModelSuggestion(Guid brandId, Guid suggestedByUserId, string modelName)
    {
        if (brandId == Guid.Empty || suggestedByUserId == Guid.Empty)
        {
            throw new ArgumentException("A model suggestion requires a brand and suggesting user.");
        }

        if (string.IsNullOrWhiteSpace(modelName) || modelName.Trim().Length > 160)
        {
            throw new ArgumentException("A model name of at most 160 characters is required.", nameof(modelName));
        }

        BrandId = brandId;
        SuggestedByUserId = suggestedByUserId;
        ModelName = modelName.Trim();
        Status = DeviceModelSuggestionStatus.Pending;
    }

    public Guid BrandId { get; private set; }
    public Guid SuggestedByUserId { get; private set; }
    public string ModelName { get; private set; } = null!;
    public DeviceModelSuggestionStatus Status { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public Guid? DeviceModelId { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    public void Approve(Guid administratorId, Guid deviceModelId)
    {
        if (deviceModelId == Guid.Empty)
        {
            throw new ArgumentException("An approved suggestion must refer to a catalogue model.", nameof(deviceModelId));
        }

        Review(administratorId, DeviceModelSuggestionStatus.Approved);
        DeviceModelId = deviceModelId;
    }

    public void Reject(Guid administratorId)
    {
        Review(administratorId, DeviceModelSuggestionStatus.Rejected);
    }

    private void Review(Guid administratorId, DeviceModelSuggestionStatus status)
    {
        if (Status != DeviceModelSuggestionStatus.Pending)
        {
            throw new InvalidOperationException("Only pending suggestions can be reviewed.");
        }

        if (administratorId == Guid.Empty)
        {
            throw new ArgumentException("A reviewing administrator is required.", nameof(administratorId));
        }

        Status = status;
        ReviewedByUserId = administratorId;
        ReviewedAt = DateTimeOffset.UtcNow;
        MarkUpdated();
    }
}
