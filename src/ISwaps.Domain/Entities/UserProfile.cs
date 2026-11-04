using ISwaps.Domain.Common;

namespace ISwaps.Domain.Entities;

public sealed class UserProfile : Entity
{
    private UserProfile()
    {
    }

    public UserProfile(Guid userId, string displayName)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A profile must belong to a user.", nameof(userId));
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("A display name is required.", nameof(displayName));
        }

        Id = userId;
        DisplayName = displayName.Trim();
    }

    public string DisplayName { get; private set; } = null!;
    public string? ProfileImageUrl { get; private set; }
    public string? State { get; private set; }
    public string? City { get; private set; }

    public void Update(
        string displayName,
        string? profileImageUrl,
        string? state,
        string? city)
    {
        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 100)
        {
            throw new ArgumentException("Display name must contain 1-100 characters.", nameof(displayName));
        }

        if (profileImageUrl?.Length > 2048)
        {
            throw new ArgumentException("Profile image URL cannot exceed 2048 characters.", nameof(profileImageUrl));
        }

        if (state?.Trim().Length > 100 || city?.Trim().Length > 100)
        {
            throw new ArgumentException("State and city cannot exceed 100 characters.");
        }

        DisplayName = displayName.Trim();
        ProfileImageUrl = string.IsNullOrWhiteSpace(profileImageUrl) ? null : profileImageUrl.Trim();
        State = string.IsNullOrWhiteSpace(state) ? null : state.Trim();
        City = string.IsNullOrWhiteSpace(city) ? null : city.Trim();
        MarkUpdated();
    }
}
