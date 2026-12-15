# iSwaps Backend Implementation Status

## Current phase
Phase 12 — Hardening, observability and production readiness

## Status
In progress

## Completed work
- Added Render Blueprint deployment configuration for the API and Next.js frontend, Docker artifacts, database `DATABASE_URL` parsing, migration pre-deployment bundling, health checks, and deployment environment documentation.
- Added an idempotent development-only listing seeder with four Unsplash-backed iPhone mock listings (iPhone 17 Pro, iPhone 16 Pro, iPhone 6, and iPhone 11 Pro). Mock records are created through the real domain and EF entities and appear through public listing APIs in Development.
- Phase 1 complete: .NET 8 solution, Clean Architecture boundaries, PostgreSQL configuration, API error handling, logging, Swagger, health checks, and setup documentation.
- Phase 2 complete: domain model, EF Core mappings, initial migration, PostgreSQL constraints, nine seeded brands/models, schema documentation, and 10 passing tests.
- Phase 3 complete: ASP.NET Core Identity with GUID users, password policy and lockout; JWT bearer access tokens; hashed, rotating and revocable refresh tokens; email verification and password recovery; account status checks; private and privacy-safe public profiles; and rate limiting.
- Phone numbers are optional and unverified by product-owner decision. No phone OTP endpoints or phone-based access gates are implemented.
- Added Phase 3 integration coverage for registration, email verification, login, refresh rotation/reuse, disabled accounts, public-profile privacy, password reset, lockout, and rate limiting.
- Applied the authentication and refresh-token migration to the local development database.
- Phase 4 complete: paginated public brand/model search, model suggestions, Admin-role-protected brand/model CRUD and suggestion review, case-insensitive slug-based duplicate prevention, and the seeded nine-brand catalogue.
- Admin role is seeded by migration; a configured existing and email-confirmed account can be bootstrapped from `ADMIN_BOOTSTRAP_EMAIL`. JWTs include the account's role claims.
- Suggestions remain separate from approved catalogue models until Admin approval. Duplicate approvals link to an existing catalogue model where names normalize to the same slug.
- Applied the `DeviceCatalogueAdminRole` migration to the local development database.
- Phase 5 complete: draft creation and editing, ownership checks, public and owner listing queries, intent-specific validation, lifecycle transitions, subscription-gated publishing, three-active-listing limit, subscription-linked expiry, and public visibility rules.
- Signed direct Cloudinary uploads use listing-bound public IDs and verify response signatures plus server-side asset format, byte count, version, HTTPS URL, and resource metadata. Images are limited to eight per listing and 10 MB in JPEG/PNG/WebP formats.
- Image deletion removes the Cloudinary asset and database record; remaining display orders are safely compacted while respecting the unique index. Legacy image rows without a Cloudinary public ID remain deletable.
- Added Phase 5 integration and adapter tests for privacy/ownership, draft eligibility, subscription gating, status transitions, listing limits, expiry, visibility, image limits/order, upload signatures, and provider metadata verification.
- Applied the listing-image migration to the local development database.
- Phase 6 complete: authenticated preference add/update/delete with ownership, active catalogue reference, brand/model consistency, and per-listing limit validation.
- Added paginated matching across owned listings or for a specific listing, covering reciprocal and either-direction one-way interest, documented scoring, listing intent/status/expiry filters, blocks, and de-duplication without exposing owner or contact details.
- Added Phase 6 integration coverage for preference CRUD/ownership, invalid brand/model pairing, direct/preference/potential matches, reverse-only interest, scoring, blocks, sell-only exclusion, de-duplication, pagination, and active swap-only preference protection.
- No database migration was required for Phase 6.
- Phase 7 complete: configurable 30-day NGN 1,500 plan, Paystack checkout initialization and server-side payment verification, explicit opt-in recurring billing, renewal cancellation, and current-subscription APIs.
- Paystack webhooks validate HMAC-SHA512 against exact raw request bytes, verify successful transactions server-to-server, and apply provider/event idempotency before changing payment or subscription state.
- Persisted subscription and payment records track initial and recurring payment outcomes; renewal failures preserve paid access until expiry, while successful renewals extend access and restore eligible listings.
- Hangfire expiry processing marks subscriptions expired and deactivates listings at the paid-period end. Paystack cancellation tokens are protected with ASP.NET Core Data Protection.
- Added Phase 7 integration and gateway coverage for payment verification, amount mismatch, webhook signature and idempotency, recurring consent/cancellation, expiry/restoration, and raw-byte signature validation.
- Applied the subscription auto-renewal migration to the local development database.
- Phase 8 implemented: one conversation per participant pair and active listing, with subscription and confirmed-email eligibility enforced only for the initiator.
- Participants can page conversation/message history, exchange text messages, track unread counts, mark incoming messages read, report conversations, and block/unblock another account.
- SignalR authenticates JWTs, restricts conversation groups to unblocked participants, and publishes messages only after they have been persisted.
- Blocking prevents new conversations and all new messages in existing conversations while retaining readable history. Recipients can reply without a subscription, and either participant can continue an existing conversation after expiry.
- Added per-user initiation, message, and report limits. These are in-process and should be replaced with a distributed limiter for multi-instance production deployments.
- Message attachments are deferred for the text-only MVP; phone verification remains disabled under the approved no-OTP decision.
- Added a migration for persisted message read timestamps and integration coverage for subscription combinations, authorization, duplicate creation, block/report/read behavior, message persistence-before-publication, and authenticated SignalR delivery.
- Phase 9 complete: public listing search now combines text, brand/model, state/city, intent, condition, storage, price-range, and swap-availability filters with stable newest and price sorting.
- Saved listings are private to the current user, idempotent on save, and limited to currently public listings; no longer public listings are omitted from discovery and saved-list responses.
- Added listing-query and saved-list indexes, endpoint/OpenAPI coverage, and integration tests for combined filters, sorting, visibility, and user isolation. Location precision remains state/city only.
- Phase 10 complete: private in-app notification listing/read APIs with unread counts; messages, potential matches, listing publication/suspension/removal, subscription activation, expiry reminders, and expiry create notifications.
- Added per-user idempotency event keys, notification ownership and retry tests, subscription expiry/reminder jobs, five-attempt Hangfire retries, recurring schedules, and an Admin-only Hangfire dashboard.
- Email and push notification delivery remain deferred until a production provider is selected.
- Phase 11 complete: an `AdminOnly` role policy protects admin routes; administrators can search accounts/listings/reports, suspend or remove listings, disable accounts, move reports through review/resolution, inspect subscriptions and immutable payment records, manage plans, view platform statistics, and query audit history.
- Disabling an account revokes its outstanding refresh tokens; existing access tokens are rejected by JWT validation while the account is disabled.
- Account, listing, report, plan, and device-suggestion review mutations persist `AdminAuditLogs` entries in the same database save as the change. Account, listing, report, and plan state changes require a caller-supplied audit reason.
- Phase 12 started: API responses now include server-generated correlation IDs and baseline security headers; exact-origin CORS is configurable through `CORS_ALLOWED_ORIGINS`, host filtering defaults to local development hosts, and HSTS/HTTPS redirection are enabled outside Development. Forwarded headers are accepted only from explicitly configured proxy IPs.
- Added `docs/PRODUCTION_READINESS.md` with secret-management, trusted-proxy, health-check, backup/restore, migration/deployment, rollback, and launch-gate procedures. The guide explicitly identifies external monitoring, provider-specific backup execution, distributed rate limiting, load testing, and legal review as outstanding deployment decisions.
- Updated the Phase 12 critical registration journey to use email confirmation, consistent with the approved no-phone-OTP decision.
- Added configurable SMTP delivery for verification and password-reset emails, with HTML/plain-text content. Verification emails contain a six-digit code; password resets use a frontend link. SMTP configuration takes precedence in Development and production; the development code/token logger remains as a local fallback when SMTP is not configured.
- Added structured listing condition disclosures: fault-check status and categorized faults, repair-history status and categorized repair entries, plus included-accessory selections. API create/update accepts `conditionDisclosure`; listing responses return it.
- Existing listing rows migrate to `NotFullyChecked` fault status and `Unknown` repair history. Omitted disclosure objects remain backward compatible: new drafts use unknown defaults, and updates preserve the existing disclosure.
- Added status/item consistency, enum, duplicate category, collection-size, and `Other` notes validation. Persistence uses JSONB with string enum values.
- Added a design-time DbContext factory so EF migration commands do not start the API host or run startup seeders.
- API project build after the change succeeded with zero warnings and zero errors. Automated tests were not run in this turn.

## Files created
- Listing workflows and contracts: `src/ISwaps.Application/Abstractions/Listings/`, `src/ISwaps.Infrastructure/Listings/ListingService.cs`
- Cloudinary adapter: `src/ISwaps.Infrastructure/Listings/CloudinaryListingImageStorage.cs`
- Listing API: `src/ISwaps.API/Contracts/ListingContracts.cs`, `src/ISwaps.API/Contracts/ListingContractMapper.cs`, `src/ISwaps.API/Controllers/ListingsController.cs`, `src/ISwaps.API/Controllers/MyListingsController.cs`
- Migration: `src/ISwaps.Infrastructure/Persistence/Migrations/20261103040549_ListingImageCloudinaryPublicId.cs`
- Structured listing disclosure domain/API/persistence: `src/ISwaps.Domain/Entities/ListingConditionDisclosure.cs`, disclosure enums in `src/ISwaps.Domain/Enums/`, `src/ISwaps.API/DesignTimeAppDbContextFactory.cs`, migration `src/ISwaps.Infrastructure/Persistence/Migrations/20261104110448_StructuredListingConditionDisclosure.cs`
- Phase 9 migration: `src/ISwaps.Infrastructure/Persistence/Migrations/20261103102855_SearchDiscoveryAndSavedListings.cs`
- Phase 10 migration: `src/ISwaps.Infrastructure/Persistence/Migrations/20261103114935_NotificationEventIdempotency.cs`
- Phase 11 audit entity, service, API contracts/controller, migration and HTTP requests: `src/ISwaps.Domain/Entities/AdminAuditLog.cs`, `src/ISwaps.Application/Abstractions/Admin/`, `src/ISwaps.Infrastructure/Admin/AdminModerationService.cs`, `src/ISwaps.API/Controllers/AdminModerationController.cs`, `src/ISwaps.API/AdminModeration.http`, `src/ISwaps.Infrastructure/Persistence/Migrations/20261103133322_AdminModerationAudit.cs`
- Phase 11 integration coverage: `tests/ISwaps.Application.Tests/AdminModerationApiTests.cs`; catalogue review audit assertions in `DeviceCatalogueApiTests.cs`
- Tests: `tests/ISwaps.Application.Tests/ListingApiTests.cs`, `ListingImageApiTests.cs`, `CloudinaryListingImageStorageTests.cs`
- API examples: `src/ISwaps.API/Listings.http`
- Swap preference and matching workflows: `src/ISwaps.Application/Abstractions/Listings/ISwapPreferenceService.cs`, `ISwapMatchingService.cs`, `SwapMatchContracts.cs`, `src/ISwaps.Infrastructure/Listings/SwapPreferenceService.cs`, `SwapMatchingService.cs`
- Swap preference and matching API: `src/ISwaps.API/Controllers/SwapPreferencesController.cs`, `SwapMatchesController.cs`, `src/ISwaps.API/SwapMatching.http`
- Phase 6 tests: `tests/ISwaps.Application.Tests/SwapMatchingApiTests.cs`

## Files modified
- Listing create/update service contracts, API DTOs/mapper/controller, EF listing configuration/model snapshot, `README.md`, `docs/DATA_MODEL.md`, `DECISIONS.md`, `IMPLEMENTATION_STATUS.md`, and `src/ISwaps.API/Listings.http` for structured condition disclosures.
- Listing domain entities and EF mapping: `src/ISwaps.Domain/Entities/Listing.cs`, `ListingImage.cs`, `src/ISwaps.Infrastructure/Persistence/Configurations/ListingConfiguration.cs`
- Infrastructure registration and EF snapshot: `src/ISwaps.Infrastructure/DependencyInjection.cs`, `src/ISwaps.Infrastructure/Persistence/Migrations/AppDbContextModelSnapshot.cs`
- Test factory and cleanup: `tests/ISwaps.Application.Tests/AccountApiFactory.cs`, `AccountApiTests.cs`
- Listing preference persistence and matching service registration: `src/ISwaps.Infrastructure/Listings/ListingService.cs`, `src/ISwaps.Infrastructure/DependencyInjection.cs`
- Swap preference domain behavior and request/response contracts: `src/ISwaps.Domain/Entities/SwapPreference.cs`, `src/ISwaps.API/Contracts/ListingContracts.cs`, `ListingContractMapper.cs`
- Documentation and decisions: `README.md`, `docs/DATA_MODEL.md`, `DECISIONS.md`, `IMPLEMENTATION_STATUS.md`

## Database changes
- Added required `Listings.ConditionDisclosure` JSONB with an explicit unknown/incomplete JSON default for existing and legacy rows. Applied migration `20261104110448_StructuredListingConditionDisclosure` to the local development database.
- Added a nullable, unique `ListingImages.PublicId` column/index. New uploads always populate it; nullable values preserve compatibility with any legacy rows.
- Applied migration `20261103040549_ListingImageCloudinaryPublicId` to the local development database.
- Added subscription auto-renew consent/state, Paystack subscription linkage, protected renewal cancellation token, and a unique provider-subscription-code index.
- Applied migration `20261103072836_SubscriptionAutoRenewal` to the local development database.
- Added nullable `Messages.ReadAt` UTC timestamps to support unread counts and read receipts.
- Applied migration `20261103090924_ConversationMessageReadAt` to the local development database.
- Applied EF migration `20261104110448_StructuredListingConditionDisclosure` to the local development database; other environments still need the migration during deployment.

## API endpoints added (Phase 5)
- `GET /api/v1/listings` — public search and pagination.
- `GET /api/v1/listings/{id}` — public active listing or owner-visible listing.
- `POST /api/v1/listings`, `PUT /api/v1/listings/{id}`, `DELETE /api/v1/listings/{id}`
- `PATCH /api/v1/listings/{id}/status`
- `GET /api/v1/users/me/listings`
- `POST /api/v1/listings/{id}/images/upload-signature`
- `POST /api/v1/listings/{id}/images`
- `DELETE /api/v1/listings/{id}/images/{imageId}`

## API endpoints added (Phase 6)
- `POST /api/v1/listings/{listingId}/preferences`
- `PUT /api/v1/preferences/{id}`
- `DELETE /api/v1/preferences/{id}`
- `GET /api/v1/matches?page=1&pageSize=20`
- `GET /api/v1/listings/{listingId}/matches?page=1&pageSize=20`

## API endpoints added (Phase 7)
- `GET /api/v1/subscriptions/plans` — public active paid plans and pricing.
- `GET /api/v1/subscriptions/me`
- `POST /api/v1/subscriptions/initialize` — recurring billing only with explicit consent.
- `POST /api/v1/subscriptions/verify` — server-side transaction verification.
- `POST /api/v1/subscriptions/cancel-renewal`
- `POST /api/v1/webhooks/paystack` — anonymous signed provider callback.

## API endpoints added (Phase 8)
- `POST|GET /api/v1/conversations`
- `GET /api/v1/conversations/{id}`
- `GET|POST /api/v1/conversations/{id}/messages`
- `PATCH /api/v1/conversations/{id}/read`
- `POST /api/v1/conversations/{id}/report`
- `POST|DELETE /api/v1/users/{userId}/block`
- Authenticated SignalR hub: `/hubs/chat`

## API endpoints added (Phase 9)
- `GET /api/v1/listings` and `GET /api/v1/listings/search` — combined filters, stable pagination, and newest/price sorting.
- `POST|DELETE /api/v1/saved-listings/{listingId}`
- `GET /api/v1/users/me/saved-listings?page=1&pageSize=20`

## API endpoints added (Phase 10)
- `GET /api/v1/notifications?page=1&pageSize=20`
- `PATCH /api/v1/notifications/{id}/read`
- `PATCH /api/v1/notifications/read-all`
- Admin-only Hangfire dashboard when enabled: `/hangfire`

## Key implementation files
- Account workflows: `src/ISwaps.Infrastructure/Identity/AccountService.cs`, `AccountService.Profiles.cs`
- Thin HTTP controllers and automatic request validation: `src/ISwaps.API/Controllers/AuthController.cs`, `src/ISwaps.API/Controllers/UsersController.cs`
- JWT and refresh-token persistence: `src/ISwaps.Infrastructure/Identity/`, `src/ISwaps.Infrastructure/Persistence/Configurations/RefreshTokenConfiguration.cs`
- Migration: `src/ISwaps.Infrastructure/Persistence/Migrations/20261102164535_AuthenticationAndRefreshTokens.cs`
- Tests: `tests/ISwaps.Application.Tests/AccountApiTests.cs`
- API examples: `src/ISwaps.API/Accounts.http`
- Catalogue controllers and contracts: `src/ISwaps.API/Controllers/DevicesController.cs`, `AdminDeviceBrandsController.cs`, `AdminDeviceModelsController.cs`, `DeviceModelSuggestionsController.cs`, `AdminDeviceSuggestionsController.cs`, `src/ISwaps.API/Contracts/DeviceCatalogueContracts.cs`
- Catalogue workflow: `src/ISwaps.Application/Abstractions/Devices/`, `src/ISwaps.Infrastructure/Devices/DeviceCatalogueService.cs`
- Admin role bootstrap and migration: `src/ISwaps.Infrastructure/Identity/AdminRoleBootstrapper.cs`, `src/ISwaps.Infrastructure/Persistence/Migrations/20261103024757_DeviceCatalogueAdminRole.cs`
- Catalogue integration tests: `tests/ISwaps.Application.Tests/DeviceCatalogueApiTests.cs`
- Catalogue API examples: `src/ISwaps.API/DeviceCatalogue.http`
- Listing workflows and image storage: `src/ISwaps.Infrastructure/Listings/`
- Thin listing controllers: `src/ISwaps.API/Controllers/ListingsController.cs`, `MyListingsController.cs`
- Listing integration and Cloudinary adapter tests: `tests/ISwaps.Application.Tests/ListingApiTests.cs`, `ListingImageApiTests.cs`, `CloudinaryListingImageStorageTests.cs`
- Listing API examples: `src/ISwaps.API/Listings.http`
- Saved listings and discovery: `src/ISwaps.Domain/Entities/SavedListing.cs`, `src/ISwaps.API/Controllers/SavedListingsController.cs`, `MySavedListingsController.cs`
- Notifications and background jobs: `src/ISwaps.Infrastructure/Notifications/`, `src/ISwaps.API/Controllers/NotificationsController.cs`, `src/ISwaps.API/Filters/HangfireAdminAuthorizationFilter.cs`
- Notification API examples and tests: `src/ISwaps.API/Notifications.http`, `tests/ISwaps.Application.Tests/NotificationApiTests.cs`
- Swap preference/matching controllers and contracts: `src/ISwaps.API/Controllers/SwapPreferencesController.cs`, `SwapMatchesController.cs`, `src/ISwaps.API/Contracts/ListingContracts.cs`
- Swap preference/matching services: `src/ISwaps.Infrastructure/Listings/SwapPreferenceService.cs`, `SwapMatchingService.cs`
- Swap preference/matching integration tests and examples: `tests/ISwaps.Application.Tests/SwapMatchingApiTests.cs`, `src/ISwaps.API/SwapMatching.http`
- Subscription and Paystack workflows: `src/ISwaps.Application/Abstractions/Subscriptions/`, `src/ISwaps.Infrastructure/Subscriptions/`
- Subscription and webhook controllers/contracts: `src/ISwaps.API/Controllers/SubscriptionsController.cs`, `PaystackWebhooksController.cs`, `src/ISwaps.API/Contracts/SubscriptionContracts.cs`
- Subscription migration: `src/ISwaps.Infrastructure/Persistence/Migrations/20261103072836_SubscriptionAutoRenewal.cs`
- Phase 7 tests and request examples: `tests/ISwaps.Application.Tests/SubscriptionApiTests.cs`, `PaystackGatewayTests.cs`, `src/ISwaps.API/Subscriptions.http`
- Conversation contracts and workflow: `src/ISwaps.Application/Abstractions/Conversations/`, `src/ISwaps.Infrastructure/Conversations/`
- Conversation API and SignalR: `src/ISwaps.API/Contracts/ConversationContracts.cs`, `Controllers/ConversationsController.cs`, `Hubs/ChatHub.cs`, `Hubs/SignalRConversationMessagePublisher.cs`
- Phase 8 migration, integration tests and request examples: `src/ISwaps.Infrastructure/Persistence/Migrations/20261103090924_ConversationMessageReadAt.cs`, `tests/ISwaps.Application.Tests/ConversationApiTests.cs`, `src/ISwaps.API/Conversations.http`

## Existing API endpoints (Phases 1–4)
- `POST /api/v1/auth/register`
- `POST /api/v1/auth/login`
- `POST /api/v1/auth/refresh`
- `POST /api/v1/auth/logout`
- `POST /api/v1/auth/verify-email`
- `POST /api/v1/auth/resend-email-verification`
- `POST /api/v1/auth/forgot-password`
- `POST /api/v1/auth/reset-password`
- `GET /api/v1/users/me`
- `PUT /api/v1/users/me`
- `GET /api/v1/users/{id}`
- `GET /api/v1/devices/brands`
- `GET /api/v1/devices/models`
- `GET /api/v1/devices/models/{id}`
- `POST /api/v1/devices/suggestions`
- `GET /api/v1/devices/suggestions/{id}`
- Admin brand CRUD: `GET|POST /api/v1/admin/device-brands`, `GET|PUT|DELETE /api/v1/admin/device-brands/{id}`
- Admin model CRUD: `GET|POST /api/v1/admin/device-models`, `GET|PUT|DELETE /api/v1/admin/device-models/{id}`
- Admin suggestion review: `GET /api/v1/admin/device-suggestions`, `POST /api/v1/admin/device-suggestions/{id}/approve`, `POST /api/v1/admin/device-suggestions/{id}/reject`

## Validation
- `dotnet build ISwaps.sln --no-restore` — passed with 0 warnings and 0 errors using a temporary output path because the running API locked its default binaries.
- `dotnet ef migrations has-pending-model-changes --no-build --project src\ISwaps.Infrastructure\ISwaps.Infrastructure.csproj --startup-project src\ISwaps.API\ISwaps.API.csproj` — no pending model changes.
- Migration `20261103102855_SearchDiscoveryAndSavedListings` is applied to the configured local database.
- Migration `20261103114935_NotificationEventIdempotency` is applied to the configured local database.
- Migration `20261103133322_AdminModerationAudit` is applied to the configured local database.
- Phase 11 build passed with 0 warnings and 0 errors; EF reports no pending model changes.
- Phase 11 admin moderation integration test: 1 passed; device catalogue admin authorization/audit tests: 3 passed.
- OpenAPI integration assertions verify subscription, conversation, discovery, saved-listing, and notification routes and their authentication requirements.
- Phase 9 focused listing/discovery/OpenAPI run: 3 passed, 0 failed.
- Phase 10 notification, job idempotency, listing/message/subscription producer, suspension, and OpenAPI tests pass.
- Phase 8 focused integration/OpenAPI run: 3 passed, 0 failed, including real SignalR delivery and rejection of nonparticipant group joins.
- Local liveness/readiness, Swagger UI and OpenAPI smoke checks passed.

## Outstanding issues
- Phase 12 is not complete. External error-monitoring integration, deployment-specific backup scheduling/storage and restore rehearsal, distributed rate limiting before multi-instance deployment, production host/CORS/proxy/TLS values, representative load testing, and privacy/security/legal sign-off remain outstanding.
- SMTP delivery and verification/password-reset email templates are implemented. Configure a real provider, sender domain, frontend URL and credentials, then verify delivery and SPF/DKIM/DMARC before production.
- Configure Cloudinary credentials and a signed upload preset restricted to JPEG/PNG/WebP and 10 MB before enabling listing image uploads. Live Cloudinary uploads were not tested because no provider credentials were supplied.
- Configure Paystack test credentials and a recurring plan matching the configured 30-day amount before exercising real provider calls. Integration tests use a fake gateway.
- The local `.env` contains development-only credentials and is gitignored. Rotate any credential disclosed in chat; never reuse development credentials or the JWT signing key in production.
- Workspace root is not a Git repository.

## Tests
- Phase 12 focused hardening/API regression run: 3 passed, 0 failed. Covered correlation/security headers, configured CORS origin, existing validation Problem Details, and Swagger authorization metadata.
- Previous Phase 8 full-suite run: 31 passed, 0 failed.
- Phase 9 listing/discovery/OpenAPI tests: 3 passed, 0 failed.
- Two Phase 9 full-suite attempts encountered intermittent PostgreSQL connection-open timeouts during test-host startup (31/32 and 30/32 passed, respectively); the affected webhook, conversation, and listing tests passed when rerun individually or by class. A clean full-suite run remains pending.
- Phase 10 full suite: 33 passed, 2 failed due to intermittent PostgreSQL connection-open timeouts; both failed tests passed when rerun individually. Build passed with 0 warnings and 0 errors; EF reports no pending model changes, and all migrations through `20261103114935_NotificationEventIdempotency` are applied.
- Phase 11 full-suite attempt: 26 passed and 10 failed from PostgreSQL connection-open timeouts while test hosts ran concurrently. All affected classes passed when rerun sequentially (19 tests passed); all 36 tests therefore passed either in the full run or the sequential reruns.
- Failed tests (if any): None attributable to Phase 9 behavior.
- Phase 5 focused run: 5 passed, 0 failed.
- Phase 6 focused run: 1 passed, 0 failed.
- Phase 7 focused run: 4 passed, 0 failed.
- Phase 8 focused integration/OpenAPI run: 3 passed, 0 failed.

## Decisions required
- None. Text-only messaging and the selected blocking behavior are recorded in `DECISIONS.md`.

## Next phase
Phase 12 — Hardening, observability and production readiness
