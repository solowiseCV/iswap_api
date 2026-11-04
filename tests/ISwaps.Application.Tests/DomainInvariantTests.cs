using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;

namespace ISwaps.Application.Tests;

public sealed class DomainInvariantTests
{
    [Fact]
    public void Listing_rejects_negative_asking_price()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateListing(askingPriceKobo: -1));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Listing_rejects_invalid_battery_health(int batteryHealth)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateListing(batteryHealthPercentage: batteryHealth));
    }

    [Fact]
    public void Conversation_rejects_same_participant_twice()
    {
        var userId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => new Conversation(Guid.NewGuid(), userId, userId));
    }

    [Fact]
    public void Conversation_stores_participants_in_canonical_order()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var conversation = new Conversation(Guid.NewGuid(), second, first);

        Assert.True(conversation.ParticipantOneUserId.CompareTo(conversation.ParticipantTwoUserId) < 0);
    }

    [Fact]
    public void Swap_preference_rejects_negative_kobo_amount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new SwapPreference(Guid.NewGuid(), Guid.NewGuid(), null, null, null, -1, null, null));
    }

    [Fact]
    public void Blocked_user_rejects_self_block()
    {
        var userId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => new BlockedUser(userId, userId));
    }

    [Fact]
    public void Suggestion_must_be_reviewed_before_it_can_be_approved_again()
    {
        var suggestion = new DeviceModelSuggestion(Guid.NewGuid(), Guid.NewGuid(), "Example model");
        suggestion.Approve(Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(DeviceModelSuggestionStatus.Approved, suggestion.Status);
        Assert.Throws<InvalidOperationException>(() => suggestion.Reject(Guid.NewGuid()));
    }

    private static Listing CreateListing(
        long? askingPriceKobo = null,
        int? batteryHealthPercentage = null) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            ListingIntent.SwapOrSell,
            DeviceCondition.Good,
            storage: null,
            colour: null,
            NetworkStatus.Unknown,
            batteryHealthPercentage,
            askingPriceKobo,
            "Device description",
            "Lagos",
            "Ikeja");
}
