# iSwaps Data Model

## Conventions

- Primary keys are UUIDs.
- Persisted timestamps use UTC `DateTimeOffset`.
- Nigerian currency amounts are integer kobo (`long` / PostgreSQL `bigint`); no money amount may be negative.
- ASP.NET Identity users and roles are persisted in Infrastructure. Domain entities refer to users using UUIDs only.
- Entity configurations explicitly specify lengths, indexes, foreign keys, and delete behavior.

## Tables and relationships

| Table | Purpose and important relationships |
|---|---|
| `AspNetUsers`, `AspNetRoles`, and Identity tables | ASP.NET Core Identity persistence; `ApplicationUser` is in Infrastructure. |
| `RefreshTokens` | Stores only SHA-256 hashes of refresh tokens, with user, token family, expiry, replacement hash, revocation timestamp, and concurrency version. Token hash is unique; user deletion is restricted. |
| `UserProfiles` | Public profile fields; primary key is also a required user FK. Does not expose email, phone, or claims. |
| `DeviceBrands` | Normalized brand catalogue; unique name and slug; inactive brands are hidden from public catalogue searches but retained for historical references. |
| `DeviceModels` | Approved catalogue models; belongs to a brand; unique slug within brand; specifications stored as `jsonb`. A listing can only reference a model row in this approved catalogue. |
| `DeviceModelSuggestions` | User-submitted model suggestions remain separate from catalogue models until approval. Records the brand, submitter, review status, reviewer, and resulting catalogue model. |
| `Listings` | Belongs to an owner and catalogue model; stores intent, condition, optional storage/colour/battery health/asking kobo, location, lifecycle status, and a structured `ConditionDisclosure` JSONB value for fault status/items, repair-history status/items, and included accessories. Owner/model deletion is restricted. Legacy rows migrate to `NotFullyChecked` and `Unknown`. |
| `ListingImages` | Belongs to a listing; stores the Cloudinary public ID for managed assets; unique display order and unique non-null public ID; deletion follows the listing. A null public ID is retained only for legacy image rows created before Cloudinary uploads were added. |
| `SwapPreferences` | Belongs to a listing and can refer to a desired brand and/or model. The two money directions are separate kobo fields. |
| `SavedListings` | Associates a user with a saved listing. The user/listing pair is unique; saved rows cascade when either parent is deleted. |
| `Conversations` | Belongs to one listing and exactly two distinct users. Participant IDs are canonicalized and constrained in ascending UUID order. Unique key is listing plus both participant IDs. |
| `Messages` | Belongs to a conversation and sender; stores an optional UTC `ReadAt` marker and is indexed by conversation and timestamp. Messages cascade only with their conversation; sender deletion is restricted. |
| `MessageAttachments` | Belongs to a message; stores URL, content type and positive file size. |
| `SubscriptionPlans` | Server-managed plan name, amount in kobo, duration in days and enabled state. The startup seeder configures the 30-day plan price (default NGN 1,500) from `SUBSCRIPTION_PLAN_AMOUNT_KOBO`. |
| `Subscriptions` | Belongs to a user and plan; stores status and UTC start/end timestamps, explicit auto-renew consent, Paystack subscription code, protected cancellation token, and last failed renewal timestamp. User/plan deletion is restricted. |
| `PaymentTransactions` | Immutable payment-attempt record with unique provider reference, optional unique provider transaction ID, amount in kobo, currency, status and optional subscription. User/subscription deletion is restricted. |
| `PaymentWebhookEvents` | Provider event idempotency records with a unique provider/event-reference pair. |
| `BlockedUsers` | Directed blocker/blocked relation; self-blocks are rejected and each pair is unique. |
| `Reports` | Reporter and at least one reported user/listing/message/conversation; resolution records reviewer and UTC resolution time. Target and user deletion is restricted. |
| `Notifications` | User-owned notification with type, content, optional resource URL, read timestamp, and optional idempotency event key. |
| `AdminAuditLogs` | Append-only administrative action record with actor, action, target, reason and UTC creation time; actor deletion is restricted. |

## Constraints and indexes

- Check constraints reject negative asking prices, swap top-ups, subscription plan prices and payment amounts.
- Battery health is nullable and, when set, must be between 0 and 100.
- Preference rows must specify a desired brand or model.
- Conversations reject identical participant IDs and enforce a canonical participant order; a unique index prevents duplicate pair/listing conversations under concurrent creation.
- Device catalogue brand/model slugs are unique; model slugs are unique within a brand. Brand and model deletions are rejected while dependent catalogue or device records reference them; deactivate brands to hide them without breaking references.
- Listing image display order is unique within each listing.
- Listing discovery indexes cover public status/expiry/order and commonly filtered location, intent, condition/storage, and price columns. Saved listings have a unique user/listing index and a user/creation-time pagination index.
- Payment provider references and provider transaction identifiers are unique.
- Paystack subscription codes are unique when present; webhook events are unique by provider and event reference.
- Refresh token hashes are unique and refresh-token records are concurrency-controlled to prevent successful reuse during simultaneous rotation.
- Webhook provider/event references and directed user-block pairs are unique.
- Reports must identify at least one target.
- Notification event keys are unique per user when present, preventing duplicate in-app notifications when a provider event or background job is retried.
- Administrative audit logs are indexed by actor/time and target/type/time; mutation and audit rows are persisted together.
- Financial records, subscriptions, reports and conversation records use restrictive delete behavior where removal could erase transaction/audit history. Owned listing images, preferences, and messages/attachments use cascade behavior.

## Domain/application validation boundary

The database enforces row-local invariants, references, and uniqueness. Authorization and cross-record rules that cannot be represented as ordinary PostgreSQL constraints remain application responsibilities:

- Listing creation and editing require an enabled account with confirmed email and an approved model. Drafts do not require a subscription; publishing does. Active listings are limited to three per user and expire at the active subscription end time. Phone numbers are optional and are not an eligibility check.
- Public listing discovery combines text, brand/model, state/city, intent, condition, storage, price, swap-availability, and sort filters; pagination uses deterministic tie-breaking. Only active, unexpired listings with active brands are returned. Location precision is limited to state and city for the MVP.
- Saved listings are private to the saving user. Saving is idempotent and accepts only currently public listings; hidden, expired, or inactive listings are omitted from the saved-listings page.
- Notifications are scoped to their owner. Message, match, listing lifecycle, subscription activation, expiry reminder, and expiry notifications use event keys; Hangfire jobs retry up to five times without duplicating notifications or subscription-expiry state changes.
- Signed direct Cloudinary uploads are limited to JPEG/PNG/WebP, 10 MB per image and eight images per listing. The API verifies upload signatures and server-side Cloudinary asset metadata before attaching an image.
- Swap matching considers only active, unexpired, non-sell-only listings with active catalogue brands; excludes the owner and either direction of a blocked-user relationship; and de-duplicates candidates across the owner's listings. Scores use 60 points for an exact desired-model match or 40 for a desired-brand match, add 15 for each satisfied storage/condition term, subtract 10 for each unmet term, and adjust by +10/-10 when reciprocal top-up terms are satisfied/unmet. The 0–100 score is an ordering aid, not a guarantee of compatibility. Reciprocal exact-model matches with satisfied terms are `DirectMatch`; other reciprocal matches are `PreferenceMatch`; one-way interest is `PotentialMatch`.
- The Phase 8 conversation and messaging workflows must verify that the initiator is not the listing owner, both participants belong to the conversation, the initiator's subscription and confirmed email permit initiation, and block policy permits the operation. Phone verification is not required.
- Conversation messages can be sent by either participant without a subscription after the conversation exists. A block prevents new conversations and messages in existing conversations but does not remove history. Message attachments are deferred for the text-only MVP.
- Attachment MIME allow-lists and upload-size limits must be enforced by the upload/application workflow.
- Payment verification and webhook signature/idempotency handling are enforced by the subscription workflow.
- The Paystack webhook HMAC-SHA512 signature is checked against the unmodified request body. Transaction status, amount, currency, reference, and customer are verified server-to-server before subscription activation. Paystack renewal cancellation tokens are protected using ASP.NET Core Data Protection and require a durable shared key ring in multi-instance deployments.

## Conversation uniqueness decision

Approved on 2 November 2026: one conversation per participant pair per listing context. The database key is `(ListingId, ParticipantOneUserId, ParticipantTwoUserId)` where participant IDs are stored in canonical order.

## Initial catalogue seed

The initial migration seeds nine brands (Apple, Samsung, Google, Tecno, Infinix, Xiaomi, Oppo, Vivo and OnePlus) and one representative model per brand. Seed identifiers are stable. EF migration seeding is applied once per migration and is repeatable when databases are created from migrations.

## Migration

The initial schema is `20261102154238_InitialCreate`. Subsequent migrations seed the `Admin` role, add Cloudinary metadata, support recurring subscriptions and message read timestamps, add saved listings and discovery indexes, enforce notification event idempotency, add administrative audit logs (`20261103133322_AdminModerationAudit`), and add structured listing condition disclosures (`20261104110448_StructuredListingConditionDisclosure`). The structured disclosure migration has been applied to the local development database. Apply all pending migrations from the `Api` directory with:

```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project src\ISwaps.Infrastructure\ISwaps.Infrastructure.csproj --startup-project src\ISwaps.API\ISwaps.API.csproj
```

The EF CLI tool is pinned in `.config\dotnet-tools.json` to match EF Core 8.
