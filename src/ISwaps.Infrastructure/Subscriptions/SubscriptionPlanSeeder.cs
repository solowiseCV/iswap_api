using ISwaps.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace ISwaps.Infrastructure.Subscriptions;

public sealed class SubscriptionPlanSeeder(
    AppDbContext dbContext,
    IConfiguration configuration)
{
    private const string PlanName = "iSwaps 30-day subscription";

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var configuredAmountText = configuration["SUBSCRIPTION_PLAN_AMOUNT_KOBO"];
        var amountKobo = string.IsNullOrWhiteSpace(configuredAmountText)
            ? 150_000L
            : long.TryParse(
                configuredAmountText,
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var configuredAmount)
                ? configuredAmount
                : 0L;
        if (amountKobo <= 0)
        {
            throw new InvalidOperationException("SUBSCRIPTION_PLAN_AMOUNT_KOBO must be greater than zero.");
        }

        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "SubscriptionPlans" ("Id", "Name", "AmountKobo", "DurationDays", "IsActive", "CreatedAt")
            VALUES ({id}, {PlanName}, {amountKobo}, 30, TRUE, {now})
            ON CONFLICT ("Name") DO UPDATE
            SET "AmountKobo" = EXCLUDED."AmountKobo",
                "DurationDays" = EXCLUDED."DurationDays",
                "UpdatedAt" = EXCLUDED."CreatedAt"
            """,
            cancellationToken);
    }
}
