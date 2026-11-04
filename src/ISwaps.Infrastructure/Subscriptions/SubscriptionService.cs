using System.Security.Cryptography;
using System.Text.Json;
using ISwaps.Application.Abstractions.Subscriptions;
using ISwaps.Domain.Entities;
using ISwaps.Domain.Enums;
using ISwaps.Infrastructure.Identity;
using ISwaps.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ISwaps.Infrastructure.Subscriptions;

public sealed class SubscriptionService(
    AppDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    IPaystackGateway paystack,
    IConfiguration configuration,
    IDataProtectionProvider dataProtectionProvider,
    ILogger<SubscriptionService> logger) : ISubscriptionService
{
    private const string Currency = "NGN";
    private const string PaystackProvider = "Paystack";
    private const int MaximumActiveListings = 3;
    private readonly IDataProtector _emailTokenProtector =
        dataProtectionProvider.CreateProtector("ISwaps.Paystack.SubscriptionEmailToken.v1");

    public async Task<IReadOnlyList<SubscriptionPlanItem>> GetPlansAsync(
        CancellationToken cancellationToken) =>
        await dbContext.SubscriptionPlans
            .AsNoTracking()
            .Where(plan => plan.IsActive && plan.AmountKobo > 0)
            .OrderBy(plan => plan.AmountKobo)
            .Select(plan => new SubscriptionPlanItem(
                plan.Id, plan.Name, plan.AmountKobo, Currency, plan.DurationDays))
            .ToArrayAsync(cancellationToken);

    public async Task<CurrentSubscriptionItem?> GetCurrentAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .Where(candidate => candidate.UserId == userId
                && (candidate.Status == SubscriptionStatus.Active
                    || candidate.Status == SubscriptionStatus.PastDue)
                && candidate.StartsAt <= now
                && candidate.EndsAt > now)
            .OrderByDescending(candidate => candidate.EndsAt)
            .Select(candidate => new
            {
                candidate.Id,
                candidate.SubscriptionPlanId,
                candidate.Status,
                candidate.StartsAt,
                candidate.EndsAt,
                candidate.AutoRenewEnabled,
                candidate.LastPaymentFailedAt
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null)
        {
            return null;
        }

        var plan = await dbContext.SubscriptionPlans
            .AsNoTracking()
            .Where(candidate => candidate.Id == subscription.SubscriptionPlanId)
            .Select(candidate => new { candidate.Name, candidate.AmountKobo })
            .SingleAsync(cancellationToken);

        return new CurrentSubscriptionItem(
            subscription.Id,
            plan.Name,
            plan.AmountKobo,
            Currency,
            subscription.Status.ToString(),
            subscription.StartsAt,
            subscription.EndsAt,
            subscription.AutoRenewEnabled,
            subscription.LastPaymentFailedAt);
    }

    public async Task<SubscriptionResult<SubscriptionPaymentInitialization>> InitializePaymentAsync(
        Guid userId,
        Guid planId,
        bool consentToAutoRenew,
        CancellationToken cancellationToken)
    {
        if (!paystack.IsConfigured)
        {
            return SubscriptionResult<SubscriptionPaymentInitialization>.Failure(
                SubscriptionOperationStatus.Unavailable,
                "PaymentProviderUnavailable",
                "The payment provider is not configured.");
        }

        if (consentToAutoRenew && string.IsNullOrWhiteSpace(paystack.RecurringPlanCode))
        {
            return SubscriptionResult<SubscriptionPaymentInitialization>.Failure(
                SubscriptionOperationStatus.Unavailable,
                "RecurringPlanUnavailable",
                "Automatic renewal is not configured for this subscription plan.");
        }

        var plan = await dbContext.SubscriptionPlans
            .SingleOrDefaultAsync(
                candidate => candidate.Id == planId && candidate.IsActive,
                cancellationToken);
        if (plan is null)
        {
            return SubscriptionResult<SubscriptionPaymentInitialization>.Failure(
                SubscriptionOperationStatus.NotFound);
        }
        if (plan.AmountKobo <= 0)
        {
            return SubscriptionResult<SubscriptionPaymentInitialization>.Failure(
                SubscriptionOperationStatus.InvalidInput,
                "InvalidSubscriptionPlan",
                "The subscription plan must have a positive price.");
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || string.IsNullOrWhiteSpace(user.Email))
        {
            return SubscriptionResult<SubscriptionPaymentInitialization>.Failure(
                SubscriptionOperationStatus.NotFound);
        }

        var reference = $"ISWAP-{userId:N}-{Guid.NewGuid():N}";
        var subscription = new Subscription(userId, plan.Id, SubscriptionStatus.Pending);
        subscription.SetAutoRenewConsent(consentToAutoRenew);
        var payment = new PaymentTransaction(userId, subscription.Id, plan.AmountKobo, Currency, reference);
        dbContext.Subscriptions.Add(subscription);
        dbContext.PaymentTransactions.Add(payment);
        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            var result = await paystack.InitializeAsync(
                user.Email,
                plan.AmountKobo,
                reference,
                configuration["PAYSTACK_CALLBACK_URL"],
                consentToAutoRenew,
                cancellationToken);
            return SubscriptionResult<SubscriptionPaymentInitialization>.Success(
                new SubscriptionPaymentInitialization(result.AuthorizationUrl, reference));
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(
                exception,
                "Paystack initialization failed for payment reference {PaymentReference}.",
                reference);
            return SubscriptionResult<SubscriptionPaymentInitialization>.Failure(
                SubscriptionOperationStatus.Unavailable,
                "PaymentInitializationFailed",
                "The payment provider could not initialize this payment. Try again later.");
        }
        catch (InvalidOperationException exception)
        {
            logger.LogError(
                exception,
                "Paystack initialization configuration failed for payment reference {PaymentReference}.",
                reference);
            return SubscriptionResult<SubscriptionPaymentInitialization>.Failure(
                SubscriptionOperationStatus.Unavailable,
                "PaymentInitializationUnavailable",
                "The payment provider is not ready to initialize this payment.");
        }
    }

    public async Task<SubscriptionResult<SubscriptionPaymentVerification>> VerifyPaymentAsync(
        Guid userId,
        string reference,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 200)
        {
            return SubscriptionResult<SubscriptionPaymentVerification>.Failure(
                SubscriptionOperationStatus.InvalidInput,
                "InvalidReference",
                "A valid payment reference is required.");
        }

        if (!paystack.IsConfigured)
        {
            return SubscriptionResult<SubscriptionPaymentVerification>.Failure(
                SubscriptionOperationStatus.Unavailable,
                "PaymentProviderUnavailable",
                "The payment provider is not configured.");
        }

        var payment = await dbContext.PaymentTransactions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.ProviderReference == reference
                    && candidate.UserId == userId,
                cancellationToken);
        if (payment is null)
        {
            return SubscriptionResult<SubscriptionPaymentVerification>.Failure(
                SubscriptionOperationStatus.NotFound);
        }

        if (payment.Status == PaymentStatus.Successful)
        {
            return await GetVerificationResultAsync(payment.SubscriptionId, reference, cancellationToken);
        }

        var verified = await paystack.VerifyAsync(reference, cancellationToken);
        var validation = ValidateVerifiedTransaction(
            payment,
            verified,
            await GetUserEmailAsync(userId));
        if (validation is not null)
        {
            if (validation.Value.Code == "PaymentNotSuccessful"
                && (string.Equals(verified.Status, "failed", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(verified.Status, "abandoned", StringComparison.OrdinalIgnoreCase)))
            {
                var failedPayment = await dbContext.PaymentTransactions
                    .SingleAsync(candidate => candidate.Id == payment.Id, cancellationToken);
                failedPayment.MarkFailed();
                if (failedPayment.SubscriptionId.HasValue)
                {
                    var pendingSubscription = await dbContext.Subscriptions.SingleAsync(
                        candidate => candidate.Id == failedPayment.SubscriptionId.Value,
                        cancellationToken);
                    pendingSubscription.CancelPending();
                }

                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return SubscriptionResult<SubscriptionPaymentVerification>.Failure(
                validation.Value.Status,
                validation.Value.Code,
                validation.Value.Description);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var trackedPayment = await dbContext.PaymentTransactions
            .SingleAsync(candidate => candidate.Id == payment.Id, cancellationToken);
        if (trackedPayment.Status != PaymentStatus.Successful)
        {
            await ApplyVerifiedInitialPaymentAsync(
                trackedPayment,
                verified,
                verified.PaidAt ?? DateTimeOffset.UtcNow,
                cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await GetVerificationResultAsync(payment.SubscriptionId, reference, cancellationToken);
    }

    public async Task<SubscriptionResult<bool>> ProcessWebhookAsync(
        byte[] rawBody,
        string? signature,
        CancellationToken cancellationToken)
    {
        if (!paystack.IsValidWebhookSignature(rawBody, signature))
        {
            return SubscriptionResult<bool>.Failure(
                SubscriptionOperationStatus.InvalidSignature,
                "InvalidWebhookSignature",
                "The Paystack webhook signature is invalid.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return SubscriptionResult<bool>.Failure(
                SubscriptionOperationStatus.InvalidInput,
                "InvalidWebhookBody",
                "The webhook body is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            var eventType = ReadString(root, "event");
            var data = ReadProperty(root, "data");
            if (eventType is null || data.ValueKind != JsonValueKind.Object)
            {
                return SubscriptionResult<bool>.Failure(
                    SubscriptionOperationStatus.InvalidInput,
                    "InvalidWebhookBody",
                    "The webhook event payload is incomplete.");
            }

            var action = eventType switch
            {
                "charge.success" => WebhookAction.ChargeSucceeded,
                "charge.failed" => WebhookAction.ChargeFailed,
                "invoice.payment_success" => WebhookAction.RenewalSucceeded,
                "invoice.payment_failed" => WebhookAction.RenewalFailed,
                "subscription.create" => WebhookAction.SubscriptionCreated,
                "subscription.not_renew" or "subscription.disable" => WebhookAction.RenewalCancelled,
                _ => WebhookAction.Ignore
            };
            if (action == WebhookAction.Ignore)
            {
                return SubscriptionResult<bool>.Success(true);
            }

            var reference = ReadString(data, "reference")
                ?? ReadNestedString(data, "transaction", "reference");
            var subscriptionCode = ReadString(data, "subscription_code")
                ?? ReadNestedString(data, "subscription", "subscription_code");
            var eventId = ReadString(data, "id")
                ?? reference
                ?? subscriptionCode;
            if (string.IsNullOrWhiteSpace(eventId))
            {
                return SubscriptionResult<bool>.Failure(
                    SubscriptionOperationStatus.InvalidInput,
                    "InvalidWebhookBody",
                    "The webhook event does not contain a usable identifier.");
            }

            var eventReference = $"{eventType}:{eventId}";
            if (await dbContext.PaymentWebhookEvents.AsNoTracking().AnyAsync(
                    item => item.Provider == PaystackProvider && item.EventReference == eventReference,
                    cancellationToken))
            {
                return SubscriptionResult<bool>.Success(true);
            }

            PaystackTransactionResult? verifiedTransaction = null;
            if (action is WebhookAction.ChargeSucceeded
                or WebhookAction.ChargeFailed
                or WebhookAction.RenewalSucceeded)
            {
                if (string.IsNullOrWhiteSpace(reference) || !paystack.IsConfigured)
                {
                    return SubscriptionResult<bool>.Failure(
                        SubscriptionOperationStatus.InvalidInput,
                        "InvalidPaymentWebhook",
                        "A payment webhook must include a verifiable transaction reference.");
                }

                verifiedTransaction = await paystack.VerifyAsync(reference, cancellationToken);
                var successful = string.Equals(
                    verifiedTransaction.Status, "success", StringComparison.OrdinalIgnoreCase);
                var failed = string.Equals(
                    verifiedTransaction.Status, "failed", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(verifiedTransaction.Status, "abandoned", StringComparison.OrdinalIgnoreCase);
                if (action == WebhookAction.ChargeFailed ? !failed : !successful)
                {
                    return SubscriptionResult<bool>.Failure(
                        SubscriptionOperationStatus.Conflict,
                        "PaymentNotSuccessful",
                        "The referenced Paystack transaction is not successful.");
                }
            }

            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            if (await dbContext.PaymentWebhookEvents.AnyAsync(
                    item => item.Provider == PaystackProvider && item.EventReference == eventReference,
                    cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return SubscriptionResult<bool>.Success(true);
            }

            var processed = action switch
            {
                WebhookAction.ChargeSucceeded =>
                    await ProcessSuccessfulPaymentWebhookAsync(
                        verifiedTransaction!, subscriptionCode, cancellationToken),
                WebhookAction.ChargeFailed =>
                    await ProcessFailedInitialPaymentWebhookAsync(
                        verifiedTransaction!, cancellationToken),
                WebhookAction.RenewalSucceeded =>
                    await ProcessSuccessfulRenewalWebhookAsync(
                        verifiedTransaction!, subscriptionCode, cancellationToken),
                WebhookAction.RenewalFailed =>
                    await ProcessFailedRenewalWebhookAsync(subscriptionCode, cancellationToken),
                WebhookAction.SubscriptionCreated =>
                    await ProcessSubscriptionCreatedWebhookAsync(data, cancellationToken),
                WebhookAction.RenewalCancelled =>
                    await ProcessRenewalCancelledWebhookAsync(subscriptionCode, cancellationToken),
                _ => true
            };
            if (!processed)
            {
                await transaction.RollbackAsync(cancellationToken);
                return SubscriptionResult<bool>.Failure(
                    SubscriptionOperationStatus.Conflict,
                    "WebhookCouldNotBeApplied",
                    "The webhook could not be matched to a subscription or payment.");
            }

            var webhookEvent = new PaymentWebhookEvent(PaystackProvider, eventReference, eventType);
            webhookEvent.MarkProcessed();
            dbContext.PaymentWebhookEvents.Add(webhookEvent);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return SubscriptionResult<bool>.Success(true);
        }
    }

    public async Task<SubscriptionResult<bool>> CancelRenewalAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var subscription = await dbContext.Subscriptions
            .Where(candidate => candidate.UserId == userId
                && candidate.AutoRenewEnabled
                && (candidate.Status == SubscriptionStatus.Active
                    || candidate.Status == SubscriptionStatus.PastDue)
                && candidate.EndsAt > now)
            .OrderByDescending(candidate => candidate.EndsAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null)
        {
            return SubscriptionResult<bool>.Failure(
                SubscriptionOperationStatus.NotFound,
                "AutoRenewalNotFound",
                "There is no active automatic renewal to cancel.");
        }

        if (string.IsNullOrWhiteSpace(subscription.PaystackSubscriptionCode)
            || string.IsNullOrWhiteSpace(subscription.ProtectedPaystackEmailToken))
        {
            return SubscriptionResult<bool>.Failure(
                SubscriptionOperationStatus.Conflict,
                "RenewalNotReady",
                "Paystack has not completed automatic renewal setup for this subscription yet.");
        }

        if (!paystack.IsConfigured)
        {
            return SubscriptionResult<bool>.Failure(
                SubscriptionOperationStatus.Unavailable,
                "PaymentProviderUnavailable",
                "The payment provider is not configured.");
        }

        string emailToken;
        try
        {
            emailToken = _emailTokenProtector.Unprotect(subscription.ProtectedPaystackEmailToken);
        }
        catch (CryptographicException exception)
        {
            logger.LogError(
                exception,
                "Could not decrypt Paystack renewal credentials for subscription {SubscriptionId}.",
                subscription.Id);
            return SubscriptionResult<bool>.Failure(
                SubscriptionOperationStatus.Unavailable,
                "RenewalCancellationUnavailable",
                "Automatic renewal cannot currently be cancelled. Contact support.");
        }

        await paystack.DisableSubscriptionAsync(
            subscription.PaystackSubscriptionCode,
            emailToken,
            cancellationToken);
        subscription.CancelAutoRenewal();
        await dbContext.SaveChangesAsync(cancellationToken);
        return SubscriptionResult<bool>.Success(true);
    }

    public async Task<int> ExpireSubscriptionsAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var expired = await dbContext.Subscriptions
            .Where(subscription => (subscription.Status == SubscriptionStatus.Active
                    || subscription.Status == SubscriptionStatus.PastDue)
                && subscription.EndsAt <= now)
            .ToArrayAsync(cancellationToken);
        foreach (var subscription in expired)
        {
            subscription.Expire();
            dbContext.Notifications.Add(new Notification(
                subscription.UserId,
                NotificationType.SubscriptionExpired,
                "Subscription expired",
                "Your subscription has expired.",
                "/api/v1/subscriptions/me",
                $"subscription-expired:{subscription.Id}"));
        }

        var expiredUsers = expired.Select(subscription => subscription.UserId).Distinct().ToArray();
        foreach (var userId in expiredUsers)
        {
            var stillSubscribed = await dbContext.Subscriptions.AnyAsync(
                subscription => subscription.UserId == userId
                    && (subscription.Status == SubscriptionStatus.Active
                        || subscription.Status == SubscriptionStatus.PastDue)
                    && subscription.StartsAt <= now
                    && subscription.EndsAt > now,
                cancellationToken);
            if (stillSubscribed)
            {
                continue;
            }

            var listings = await dbContext.Listings
                .Where(listing => listing.OwnerId == userId
                    && listing.Status == ListingStatus.Active
                    && listing.ExpiresAt <= now)
                .ToArrayAsync(cancellationToken);
            foreach (var listing in listings)
            {
                listing.ChangeStatus(ListingStatus.InactiveSubscription);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return expired.Length;
    }

    private async Task ApplyVerifiedInitialPaymentAsync(
        PaymentTransaction payment,
        PaystackTransactionResult verified,
        DateTimeOffset verifiedAt,
        CancellationToken cancellationToken)
    {
        var subscription = await dbContext.Subscriptions
            .Include(candidate => candidate.PaymentTransactions)
            .SingleAsync(
                candidate => candidate.Id == payment.SubscriptionId && candidate.UserId == payment.UserId,
                cancellationToken);
        if (subscription.Status != SubscriptionStatus.Pending)
        {
            if (subscription.Status is SubscriptionStatus.Active or SubscriptionStatus.PastDue)
            {
                payment.MarkVerified(verified.TransactionId, verifiedAt);
                return;
            }

            throw new InvalidOperationException("The payment is not linked to a pending subscription.");
        }

        var plan = await dbContext.SubscriptionPlans
            .SingleAsync(candidate => candidate.Id == subscription.SubscriptionPlanId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var currentEnd = await dbContext.Subscriptions
            .Where(candidate => candidate.UserId == payment.UserId
                && candidate.Id != subscription.Id
                && (candidate.Status == SubscriptionStatus.Active
                    || candidate.Status == SubscriptionStatus.PastDue)
                && candidate.EndsAt > now)
            .Select(candidate => candidate.EndsAt)
            .MaxAsync(cancellationToken);
        var startsAt = currentEnd.HasValue && currentEnd.Value > now ? currentEnd.Value : now;
        var endsAt = startsAt.AddDays(plan.DurationDays);

        payment.MarkVerified(verified.TransactionId, verifiedAt);
        subscription.Activate(startsAt, endsAt);
        dbContext.Notifications.Add(new Notification(
            payment.UserId,
            NotificationType.SubscriptionActivated,
            "Subscription activated",
            "Your subscription is active.",
            "/api/v1/subscriptions/me",
            $"subscription-activated:{subscription.Id}"));
        await ExtendAndRestoreListingsAsync(payment.UserId, endsAt, cancellationToken);
    }

    private async Task<bool> ProcessSuccessfulPaymentWebhookAsync(
        PaystackTransactionResult verified,
        string? subscriptionCode,
        CancellationToken cancellationToken)
    {
        var payment = await dbContext.PaymentTransactions
            .SingleOrDefaultAsync(
                candidate => candidate.ProviderReference == verified.Reference,
                cancellationToken);
        if (payment is not null)
        {
            var validation = ValidateVerifiedTransaction(
                payment,
                verified,
                await GetUserEmailAsync(payment.UserId));
            if (validation is not null)
            {
                logger.LogWarning(
                    "Ignoring Paystack webhook with mismatched amount, currency, owner, or reference for {PaymentReference}.",
                    verified.Reference);
                return false;
            }

            if (payment.Status != PaymentStatus.Successful)
            {
                await ApplyVerifiedInitialPaymentAsync(
                    payment, verified, verified.PaidAt ?? DateTimeOffset.UtcNow, cancellationToken);
            }

            return true;
        }

        return await ProcessSuccessfulRenewalWebhookAsync(verified, subscriptionCode, cancellationToken);
    }

    private async Task<bool> ProcessFailedInitialPaymentWebhookAsync(
        PaystackTransactionResult verified,
        CancellationToken cancellationToken)
    {
        var payment = await dbContext.PaymentTransactions.SingleOrDefaultAsync(
            candidate => candidate.ProviderReference == verified.Reference,
            cancellationToken);
        if (payment is null)
        {
            return false;
        }

        var validation = ValidateVerifiedTransaction(
            payment,
            verified,
            await GetUserEmailAsync(payment.UserId),
            requireSuccess: false);
        if (validation is not null)
        {
            return false;
        }

        payment.MarkFailed();
        if (payment.SubscriptionId.HasValue)
        {
            var subscription = await dbContext.Subscriptions.SingleAsync(
                candidate => candidate.Id == payment.SubscriptionId.Value,
                cancellationToken);
            subscription.CancelPending();
        }

        return true;
    }

    private async Task<bool> ProcessSuccessfulRenewalWebhookAsync(
        PaystackTransactionResult verified,
        string? subscriptionCode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subscriptionCode))
        {
            return false;
        }

        var subscription = await dbContext.Subscriptions
            .Include(candidate => candidate.PaymentTransactions)
            .SingleOrDefaultAsync(
                candidate => candidate.PaystackSubscriptionCode == subscriptionCode
                    && candidate.AutoRenewEnabled,
                cancellationToken);
        if (subscription is null)
        {
            return false;
        }

        var plan = await dbContext.SubscriptionPlans
            .SingleAsync(candidate => candidate.Id == subscription.SubscriptionPlanId, cancellationToken);
        if (verified.AmountKobo != plan.AmountKobo
            || !string.Equals(verified.Currency, Currency, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(verified.CustomerEmail, await GetUserEmailAsync(subscription.UserId), StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(
                "Ignoring Paystack renewal with mismatched amount, currency, or owner for subscription {SubscriptionId}.",
                subscription.Id);
            return false;
        }

        var existingPayment = await dbContext.PaymentTransactions
            .SingleOrDefaultAsync(
                candidate => candidate.ProviderReference == verified.Reference,
                cancellationToken);
        if (existingPayment?.Status == PaymentStatus.Successful)
        {
            return true;
        }

        if (existingPayment is not null
            && (existingPayment.UserId != subscription.UserId
                || existingPayment.SubscriptionId != subscription.Id
                || existingPayment.AmountKobo != plan.AmountKobo
                || !string.Equals(existingPayment.Currency, Currency, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var payment = existingPayment ?? new PaymentTransaction(
            subscription.UserId,
            subscription.Id,
            verified.AmountKobo,
            verified.Currency,
            verified.Reference);
        if (existingPayment is null)
        {
            dbContext.PaymentTransactions.Add(payment);
        }

        payment.MarkVerified(verified.TransactionId, verified.PaidAt ?? DateTimeOffset.UtcNow);
        var now = DateTimeOffset.UtcNow;
        var startsAt = subscription.EndsAt.HasValue && subscription.EndsAt.Value > now
            ? subscription.EndsAt.Value
            : now;
        subscription.Extend(startsAt.AddDays(plan.DurationDays));
        await ExtendAndRestoreListingsAsync(
            subscription.UserId,
            subscription.EndsAt!.Value,
            cancellationToken);
        return true;
    }

    private async Task<bool> ProcessFailedRenewalWebhookAsync(
        string? subscriptionCode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subscriptionCode))
        {
            return false;
        }

        var subscription = await dbContext.Subscriptions.SingleOrDefaultAsync(
            candidate => candidate.PaystackSubscriptionCode == subscriptionCode
                && candidate.AutoRenewEnabled,
            cancellationToken);
        if (subscription is null)
        {
            return false;
        }

        subscription.RecordPaymentFailure(DateTimeOffset.UtcNow);
        return true;
    }

    private async Task<bool> ProcessSubscriptionCreatedWebhookAsync(
        JsonElement data,
        CancellationToken cancellationToken)
    {
        var code = ReadString(data, "subscription_code");
        var emailToken = ReadString(data, "email_token");
        var email = ReadNestedString(data, "customer", "email");
        var planCode = ReadNestedString(data, "plan", "plan_code");
        if (string.IsNullOrWhiteSpace(code)
            || string.IsNullOrWhiteSpace(emailToken)
            || string.IsNullOrWhiteSpace(email)
            || !string.Equals(planCode, paystack.RecurringPlanCode, StringComparison.Ordinal))
        {
            return false;
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return false;
        }

        var subscription = await dbContext.Subscriptions
            .Where(candidate => candidate.UserId == user.Id
                && candidate.AutoRenewEnabled
                && candidate.PaystackSubscriptionCode == null
                && (candidate.Status == SubscriptionStatus.Pending
                    || candidate.Status == SubscriptionStatus.Active))
            .OrderByDescending(candidate => candidate.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null)
        {
            return false;
        }

        subscription.SetPaystackRenewalDetails(code, _emailTokenProtector.Protect(emailToken));
        return true;
    }

    private async Task<bool> ProcessRenewalCancelledWebhookAsync(
        string? subscriptionCode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subscriptionCode))
        {
            return false;
        }

        var subscription = await dbContext.Subscriptions.SingleOrDefaultAsync(
            candidate => candidate.PaystackSubscriptionCode == subscriptionCode
                && candidate.AutoRenewEnabled,
            cancellationToken);
        if (subscription is null)
        {
            return true;
        }

        subscription.CancelAutoRenewal();
        return true;
    }

    private async Task ExtendAndRestoreListingsAsync(
        Guid userId,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var activeListings = await dbContext.Listings
            .Where(listing => listing.OwnerId == userId && listing.Status == ListingStatus.Active)
            .OrderBy(listing => listing.CreatedAt)
            .ToArrayAsync(cancellationToken);
        foreach (var listing in activeListings)
        {
            listing.SetExpiry(expiresAt);
        }

        var availableSlots = Math.Max(0, MaximumActiveListings - activeListings.Length);
        if (availableSlots == 0)
        {
            return;
        }

        var inactiveListings = await dbContext.Listings
            .Where(listing => listing.OwnerId == userId
                && listing.Status == ListingStatus.InactiveSubscription)
            .OrderBy(listing => listing.PublishedAt)
            .ThenBy(listing => listing.CreatedAt)
            .Take(availableSlots)
            .ToArrayAsync(cancellationToken);
        foreach (var listing in inactiveListings)
        {
            listing.ChangeStatus(ListingStatus.Active);
            listing.SetExpiry(expiresAt);
        }
    }

    private async Task<SubscriptionResult<SubscriptionPaymentVerification>> GetVerificationResultAsync(
        Guid? subscriptionId,
        string reference,
        CancellationToken cancellationToken)
    {
        if (subscriptionId is null)
        {
            return SubscriptionResult<SubscriptionPaymentVerification>.Failure(
                SubscriptionOperationStatus.Conflict,
                "SubscriptionMissing",
                "The payment has no linked subscription.");
        }

        var subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .SingleAsync(candidate => candidate.Id == subscriptionId, cancellationToken);
        return SubscriptionResult<SubscriptionPaymentVerification>.Success(
            new SubscriptionPaymentVerification(
                reference,
                subscription.Status.ToString(),
                subscription.StartsAt,
                subscription.EndsAt));
    }

    private static (SubscriptionOperationStatus Status, string Code, string Description)?
        ValidateVerifiedTransaction(
            PaymentTransaction expected,
            PaystackTransactionResult verified,
            string expectedEmail,
            bool requireSuccess = true)
    {
        if (!string.Equals(expected.ProviderReference, verified.Reference, StringComparison.Ordinal))
        {
            return (SubscriptionOperationStatus.Conflict, "ReferenceMismatch", "The payment reference does not match.");
        }

        if (expected.AmountKobo != verified.AmountKobo
            || !string.Equals(expected.Currency, verified.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return (SubscriptionOperationStatus.Conflict, "PaymentAmountMismatch", "The verified amount or currency does not match.");
        }

        if (!string.Equals(expectedEmail, verified.CustomerEmail, StringComparison.OrdinalIgnoreCase))
        {
            return (SubscriptionOperationStatus.Conflict, "PaymentOwnerMismatch", "The verified payment customer does not match.");
        }

        if (requireSuccess
            && !string.Equals(verified.Status, "success", StringComparison.OrdinalIgnoreCase))
        {
            return (SubscriptionOperationStatus.Conflict, "PaymentNotSuccessful", "The payment has not succeeded.");
        }

        return null;
    }

    private async Task<string> GetUserEmailAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user?.Email ?? string.Empty;
    }

    private static JsonElement ReadProperty(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(propertyName, out var property)
            ? property
            : default;

    private static string? ReadString(JsonElement element, string propertyName)
    {
        var property = ReadProperty(element, propertyName);
        return property.ValueKind == JsonValueKind.String ? property.GetString() : null;
    }

    private static string? ReadNestedString(
        JsonElement element,
        string parentProperty,
        string propertyName) =>
        ReadString(ReadProperty(element, parentProperty), propertyName);

    private enum WebhookAction
    {
        Ignore,
        ChargeSucceeded,
        ChargeFailed,
        RenewalSucceeded,
        RenewalFailed,
        SubscriptionCreated,
        RenewalCancelled
    }
}
