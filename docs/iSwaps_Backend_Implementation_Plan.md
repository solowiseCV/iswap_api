# iSwaps Backend Implementation Plan

**Document type:** Agent-executable engineering plan\
**Product:** iSwaps\
**Version:** 1.0\
**Date:** 2 November 2026\
**Scope:** Backend only. Frontend implementation will be specified in a
separate document later.

------------------------------------------------------------------------

## 1. Mission

Build the backend for **iSwaps**, a peer-to-peer smartphone marketplace
that connects people who want to swap or sell their devices.

iSwaps is a connection platform, not a phone dealer or transaction
intermediary. Users discover listings, find potential swap partners,
communicate and independently negotiate prices, top-ups, inspections,
payments and logistics.

The platform:

-   Does not own or hold device inventory.
-   Does not collect purchase prices or swap top-ups between users.
-   Does not arrange delivery or logistics.
-   Does collect subscription payments for access to platform features.
-   Does provide listings, discovery, matching, messaging, account
    management and moderation tools.

The AI coding agent must implement this backend incrementally, phase by
phase, following the acceptance criteria in this document.

**Do not start frontend development.** Do not create Next.js pages,
React components or frontend styling. Expose a clean, documented API
that a separate frontend can consume later.

------------------------------------------------------------------------

## 2. Product decisions already made

Treat these as confirmed requirements. Do not change them without asking
the product owner.

  -----------------------------------------------------------------------
  Area                                Decision
  ----------------------------------- -----------------------------------
  Product name                        iSwaps

  Initial market                      Nigeria

  Device scope                        All smartphone brands, not iPhones
                                      only

  Marketplace model                   Peer-to-peer listings

  Listing intentions                  Swap only, swap or sell, sell only

  Subscription                        Monthly subscription

  Subscription coverage               One subscription covers active
                                      listing privileges and the ability
                                      to initiate conversations

  Chat initiation                     Only a user with an active
                                      subscription can initiate a new
                                      conversation

  Chat replies                        A recipient can reply without an
                                      active subscription

  Listing/payment relationship        Subscription payments go to iSwaps;
                                      device purchase payments and swap
                                      top-ups happen independently
                                      between users
                                      
  Logistics                           Users arrange logistics themselves

  Device inspection                   Users inspect devices themselves;
                                      iSwaps does not guarantee device
                                      condition

  Architecture                        Modular monolith using Clean
                                      Architecture

  Backend framework                   ASP.NET Core .NET 8

  Persistence                         PostgreSQL + Entity Framework Core

  Application patterns                CQRS + MediatR where useful

  Real-time messaging                 SignalR

  Subscription provider               Paystack

  Image storage                       Cloudinary

  Background jobs                     Hangfire

  Initial delivery                    Backend API and supporting services
                                      only
  -----------------------------------------------------------------------

### Subscription behaviour

1.  A user must have an active subscription to publish or maintain
    active listings.
2.  A user must have an active subscription to initiate a new
    conversation.
3.  A recipient may read and reply to an existing conversation without a
    subscription.
4.  When a subscription expires, the user's active listings become
    inactive/unpublished; they are not deleted.
5.  When a subscription expires, the user cannot initiate new
    conversations.
6.  Existing conversations and message history remain accessible.
7.  A recipient may continue replying to an existing conversation even
    if their subscription has expired.
8.  Renewing a subscription restores eligible listing and initiation
    privileges.
9.  The backend is authoritative for all subscription checks. Frontend
    checks are not security controls.
10. Payment activation must be based on verified Paystack payment
    evidence, not a client-side success redirect.

**Important clarification:** A user who is a recipient in a conversation
is not required to subscribe just to respond. Do not accidentally apply
the initiator subscription rule to message replies.

------------------------------------------------------------------------

## 3. Agent operating instructions

The coding agent must follow these rules throughout implementation.

### 3.1 Work in phases

-   Execute phases in the order defined below.
-   Do not skip ahead to later phases.
-   Do not begin the next phase until the current phase's acceptance
    criteria pass.
-   At the end of each phase, report what changed, files
    created/modified, commands run, test results, outstanding issues and
    decisions needed.
-   Keep a concise `IMPLEMENTATION_STATUS.md` file updated in the
    repository.
-   Keep `DECISIONS.md` updated when an approved technical decision is
    made.
-   If an important requirement is ambiguous, stop and ask instead of
    inventing a business rule.
-   Do not claim a test passed unless it was actually run and passed.

### 3.2 Repository and code quality

-   Inspect the existing repository before creating or replacing files.
-   Preserve existing working code unless a change is required and
    explained.
-   Use clear, descriptive names and small, focused classes.
-   Avoid oversized controllers and handlers.
-   Keep business rules out of controllers.
-   Avoid unnecessary abstractions and premature microservices.
-   Use dependency injection and configuration through options.
-   Use async APIs and cancellation tokens where appropriate.
-   Use UTC for persisted timestamps.
-   Use `decimal` only where decimal arithmetic is needed; use integer
    minor units for monetary values.
-   Use database constraints and transactions for important invariants.
-   Never commit secrets, API keys, connection strings with credentials
    or production tokens.
-   Do not hardcode environment-specific URLs or secrets.
-   Add XML/API documentation where it materially helps API consumers.
-   Follow the repository's established formatting and naming
    conventions.

### 3.3 Architecture boundaries

Use these dependency directions:

-   `Domain`: depends on no other application layer.
-   `Application`: depends on `Domain`.
-   `Infrastructure`: implements interfaces defined by `Application` and
    references `Application` and `Domain`.
-   `API`: composes the application and infrastructure layers.

The Domain must not reference:

-   ASP.NET Core.
-   Entity Framework Core.
-   Infrastructure.
-   ASP.NET Identity implementation types.
-   Paystack SDK types.
-   Cloudinary SDK types.
-   SignalR infrastructure types.

Keep `ApplicationUser` and Identity persistence in Infrastructure.
Domain entities should refer to user IDs (for example, `Guid`) rather
than an Identity user class.

### 3.4 Testing expectations

-   Add unit tests for domain rules and application services.
-   Add integration tests for database-backed workflows and API
    authorization.
-   Test negative paths, not only successful paths.
-   Test subscription and conversation rules especially carefully.
-   Use Paystack test credentials and mocked/test-mode integration where
    possible.
-   Do not use real payments during automated tests.
-   Do not make external service calls in ordinary unit tests.

------------------------------------------------------------------------

## 4. Proposed solution structure

Use this as the target structure. Adjust only when the repository
already has a sound equivalent structure.

``` text
ISwaps/
├── ISwaps.sln
├── src/
│   ├── ISwaps.Domain/
│   │   ├── Common/
│   │   ├── Entities/
│   │   ├── Enums/
│   │   ├── ValueObjects/
│   │   ├── Events/
│   │   └── Exceptions/
│   │
│   ├── ISwaps.Application/
│   │   ├── Abstractions/
│   │   ├── Common/
│   │   ├── Behaviours/
│   │   └── Features/
│   │       ├── Authentication/
│   │       ├── Users/
│   │       ├── Devices/
│   │       ├── Listings/
│   │       ├── SwapPreferences/
│   │       ├── Matching/
│   │       ├── Conversations/
│   │       ├── Messages/
│   │       ├── Subscriptions/
│   │       ├── Payments/
│   │       ├── Notifications/
│   │       └── Reports/
│   │
│   ├── ISwaps.Infrastructure/
│   │   ├── Identity/
│   │   ├── Persistence/
│   │   ├── Payments/
│   │   ├── Storage/
│   │   ├── BackgroundJobs/
│   │   ├── Messaging/
│   │   └── Services/
│   │
│   └── ISwaps.API/
│       ├── Controllers/
│       ├── Hubs/
│       ├── Middleware/
│       ├── Extensions/
│       ├── Filters/
│       └── Program.cs
│
├── tests/
│   ├── ISwaps.Domain.Tests/
│   ├── ISwaps.Application.Tests/
│   └── ISwaps.IntegrationTests/
│
├── docs/
│   ├── API_OVERVIEW.md
│   ├── DATA_MODEL.md
│   └── SECURITY_NOTES.md
│
├── IMPLEMENTATION_STATUS.md
├── DECISIONS.md
└── README.md
```

Suggested NuGet packages, subject to compatibility and necessity:

-   `Microsoft.EntityFrameworkCore`
-   `Npgsql.EntityFrameworkCore.PostgreSQL`
-   `Microsoft.AspNetCore.Identity.EntityFrameworkCore`
-   `MediatR`
-   `FluentValidation`
-   `Microsoft.AspNetCore.Authentication.JwtBearer` if JWT bearer
    authentication is selected
-   `Hangfire.AspNetCore`
-   `Hangfire.PostgreSql`
-   `Microsoft.AspNetCore.SignalR`
-   `Serilog.AspNetCore` or the repository's chosen structured logging
    provider
-   `Microsoft.AspNetCore.OpenApi` / Swagger tooling
-   `xunit`, `FluentAssertions` (if licensed/approved for the project),
    and test host packages

Do not add every package blindly. Confirm the supported .NET 8 version
and use compatible package versions.

------------------------------------------------------------------------

# 5. Domain model and business concepts

The following is the initial conceptual model. Refine relationships and
constraints during Phase 2 and document the final schema.

## 5.1 Identity and profiles

Identity is implemented in Infrastructure.

Potential entities/tables:

-   `ApplicationUser`
-   `UserProfile`
-   `BlockedUser`

User profile information may include:

-   Display name.
-   Profile image URL.
-   State.
-   City.
-   Phone verification status.
-   Created date.

Do not expose email, phone number, internal identity claims or private
account fields in public profile responses.

Phone number verification is required before a user can publish a
listing or initiate a conversation.

## 5.2 Device catalogue

Use a normalised catalogue rather than storing arbitrary brand/model
strings on every listing.

Suggested entities:

-   `DeviceBrand`
-   `DeviceModel`
-   `DeviceVariant` (optional if needed for model/storage/region
    variants)

Examples of brands include Apple, Samsung, Google, Tecno, Infinix,
Xiaomi, Oppo, Vivo, OnePlus and others.

Requirements:

-   Support all smartphone brands.
-   Support catalogue search.
-   Support admin creation and maintenance of brands/models.
-   Allow a user to suggest a missing model.
-   Do not silently create unmoderated duplicate catalogue records.
-   Store device-specific specifications flexibly where manufacturers
    differ.
-   Do not require battery-health percentage for every Android device.
-   A listing may include user-entered details not represented in the
    catalogue.

## 5.3 Listings

A listing represents a device owned by a user and offered for swap, sale
or both.

Suggested fields:

-   `Id`
-   `OwnerId`
-   `DeviceModelId`
-   `Intent` (`SwapOnly`, `SwapOrSell`, `SellOnly`)
-   `Condition`
-   `Storage`
-   `Colour`
-   `NetworkStatus`
-   `BatteryHealthPercentage` (nullable)
-   `AskingPriceKobo` (nullable)
-   `Description`
-   `State`
-   `City`
-   `Status`
-   `CreatedAt`
-   `UpdatedAt`
-   `PublishedAt`
-   `ExpiresAt` (if listing expiry is implemented separately from
    subscription expiry)

Listing statuses should distinguish at least:

-   Draft
-   Active
-   Paused
-   InactiveSubscription
-   Sold
-   Swapped
-   Removed
-   Suspended

Do not delete listings automatically when a subscription expires. Change
their status so the owner can restore them after renewal.

A listing can have multiple `ListingImage` records, each with an image
URL and display order.

## 5.4 Swap preferences

A listing may have multiple desired-device preferences.

Each preference should support:

-   Desired brand/model or catalogue model.
-   Optional storage preference.
-   Optional minimum acceptable condition.
-   Maximum amount the listing owner is willing to add.
-   Amount the owner expects to receive, if applicable.
-   Optional notes.

**Money direction must be explicit.** Do not use one ambiguous
`TopUpAmount` field for both directions.

Store Nigerian naira in integer kobo using `long` or another appropriate
integer type. Validate non-negative amounts and reasonable limits.

## 5.5 Conversations and messages

Suggested entities:

-   `Conversation`
-   `ConversationParticipant`
-   `Message`
-   `MessageAttachment` (if images/files are supported)

A conversation should be associated with the relevant listing or
listings where appropriate.

Requirements:

-   One-to-one user conversations for MVP.
-   A user cannot start a conversation with themselves.
-   A conversation must have exactly two distinct participants for the
    MVP.
-   A user can only read/send messages in conversations they participate
    in.
-   A blocked relationship prevents new conversation initiation and
    messaging according to the defined block policy.
-   Prevent duplicate conversation creation for the same participant
    pair and listing context.
-   Store message timestamps in UTC.
-   Persist messages before broadcasting them through SignalR.
-   Validate image attachments and limit their size/type.
-   Do not expose private contact information automatically.

Use a canonical participant-pair key or equivalent database constraint
to prevent race-condition duplicates. Define whether the same two users
can have separate conversations for separate listings; recommended
default is one conversation per participant pair and listing context.

## 5.6 Subscriptions and payments

Suggested entities:

-   `SubscriptionPlan`
-   `Subscription`
-   `PaymentTransaction`
-   `PaymentWebhookEvent` or equivalent idempotency record

Subscription statuses:

-   Pending
-   Active
-   Expired
-   Cancelled
-   PastDue (only if recurring billing is implemented)
-   Suspended

Payment statuses:

-   Initialized
-   Pending
-   Successful
-   Failed
-   Reversed
-   Refunded

Requirements:

-   Store amount in kobo.
-   Store provider reference with a unique database constraint.
-   Store provider transaction identifiers where available.
-   Keep an immutable record of payment attempts.
-   Verify payments server-to-server with Paystack.
-   Process webhooks idempotently.
-   Do not activate a subscription twice for the same payment.
-   Define renewal extension rules and test boundary dates.
-   Do not trust amount, currency, status or user ID supplied by the
    browser.
-   Use the plan amount stored on the server when initializing payment.

Initial plan duration is 30 days. Pricing should be configurable through
seeded/admin-managed plan data rather than hardcoded into business
logic. A suggested initial price is ₦2,000, but the product owner must
approve the launch price before production.

## 5.7 Reports, blocks and notifications

Suggested entities:

-   `Report`
-   `BlockedUser`
-   `Notification`

Reports should identify:

-   Reporter.
-   Reported user and/or listing/message/conversation.
-   Reason.
-   Optional explanation.
-   Status.
-   Admin resolution.
-   Created and resolved timestamps.

Notifications should cover events such as:

-   New message.
-   New potential match.
-   Listing published/suspended.
-   Subscription activated/expiring/expired.
-   Report outcome where appropriate.

Do not create notifications for every internal event unless useful to
the user.

------------------------------------------------------------------------

# 6. Phased execution plan

## Phase 0 --- Repository inspection and implementation plan

### Objective

Understand the existing workspace and prepare a safe implementation
approach before changing code.

### Tasks

1.  Inspect all existing files and project structure.
2.  Check installed .NET SDKs and runtimes.
3.  Check whether a solution or projects already exist.
4.  Inspect current NuGet package versions.
5.  Identify existing code that can be reused.
6.  Check the current database setup and available PostgreSQL
    environment.
7.  Identify any secrets/configuration files and ensure they are not
    exposed.
8.  Create or update `IMPLEMENTATION_STATUS.md`.
9.  Create or update `DECISIONS.md`.
10. Record any conflicts between the existing code and this plan.

### Deliverables

-   Repository inspection summary.
-   Proposed final project structure.
-   Dependency map.
-   Initial risk list.
-   Implementation status file.

### Acceptance criteria

-   No existing working code has been overwritten.
-   The agent has identified the actual current repository state.
-   No secrets are printed into logs or committed.
-   Product/architecture conflicts are reported before implementation.

------------------------------------------------------------------------

## Phase 1 --- Solution foundation and infrastructure setup

### Objective

Create a compiling backend solution with correct Clean Architecture
boundaries.

### Tasks

1.  Create the solution and projects if they do not already exist.
2.  Configure project references according to the architecture
    boundaries.
3.  Add only required NuGet packages.
4.  Configure nullable reference types and implicit usings consistently.
5.  Configure PostgreSQL connection through configuration/options.
6.  Configure dependency injection extension methods.
7.  Add environment-specific configuration examples without secrets.
8.  Configure structured logging.
9.  Configure global exception handling and consistent API error
    responses.
10. Configure Swagger/OpenAPI for development.
11. Add health-check endpoints for application and database health.
12. Add a basic test project and ensure it runs.
13. Create an initial README with local setup instructions.

### Expected API conventions

-   Base route: `/api/v1`
-   JSON request/response bodies.
-   Appropriate HTTP status codes.
-   Consistent validation error format.
-   Pagination for list endpoints.
-   UTC timestamps in API responses.
-   No database entities returned directly from controllers.

### Acceptance criteria

-   `dotnet build` succeeds.
-   `dotnet test` succeeds.
-   API starts locally.
-   Database connectivity is verified.
-   Swagger is accessible in development.
-   Architecture references are correct.
-   A health endpoint returns healthy when dependencies are available.
-   No frontend project is created.

------------------------------------------------------------------------

## Phase 2 --- Domain model, persistence and migrations

### Objective

Build the core domain model and database schema before implementing
business workflows.

### Tasks

1.  Define base entity/auditing conventions.
2.  Define enums and value objects.
3.  Implement device brand/model catalogue entities.
4.  Implement listing and listing-image entities.
5.  Implement swap-preference entities.
6.  Implement conversation, participant and message entities.
7.  Implement subscription, plan and payment transaction entities.
8.  Implement report, block and notification entities.
9.  Configure EF Core relationships and indexes.
10. Configure decimal/integer money representation consistently; prefer
    integer kobo.
11. Configure unique constraints and check constraints.
12. Configure delete behaviours explicitly.
13. Add database context and entity configurations.
14. Create initial migration.
15. Apply migration to a development database.
16. Add seed data for initial device brands and a small representative
    set of models.
17. Document the final data model in `docs/DATA_MODEL.md`.

### Important constraints

-   A listing owner must exist.
-   A listing must reference a valid catalogue model or approved custom
    model.
-   Asking price may be null for swap-only listings.
-   Swap preferences must belong to a listing.
-   Money amounts cannot be negative.
-   A conversation must have two distinct participants in MVP.
-   Payment references must be unique.
-   A user must not have duplicate block records for the same target.
-   Do not cascade-delete financial records or audit history.

### Acceptance criteria

-   Migrations apply successfully to a clean database.
-   EF Core relationships are verified.
-   Constraints prevent invalid data.
-   Seed data is repeatable/idempotent.
-   Unit tests cover important domain invariants.
-   No Infrastructure or Identity dependency leaks into Domain.

------------------------------------------------------------------------

## Phase 3 --- Authentication, profiles and account security

### Objective

Implement secure user registration, login and profile management.

### Tasks

1.  Implement `ApplicationUser` in Infrastructure.Identity.
2.  Configure ASP.NET Core Identity with GUID keys.
3.  Configure password policy and account lockout.
4.  Implement registration.
5.  Implement login.
6.  Implement access-token and refresh-token flow.
7.  Choose and document secure refresh-token storage/rotation.
8.  Implement email verification.
9.  Define an SMS/OTP provider abstraction.
10. Implement phone verification through a selected provider or a test
    implementation.
11. Implement forgot-password and reset-password workflows.
12. Implement current-user profile retrieval and updates.
13. Implement public profile retrieval with privacy-safe fields.
14. Implement account status/disabled-user checks.
15. Add rate limiting to login, registration, OTP and password-reset
    endpoints.
16. Add tests for authentication and authorization.

### API endpoints

-   `POST /api/v1/auth/register`
-   `POST /api/v1/auth/login`
-   `POST /api/v1/auth/refresh`
-   `POST /api/v1/auth/logout`
-   `POST /api/v1/auth/verify-email`
-   `POST /api/v1/auth/resend-email-verification`
-   `POST /api/v1/auth/verify-phone`
-   `POST /api/v1/auth/resend-phone-otp`
-   `POST /api/v1/auth/forgot-password`
-   `POST /api/v1/auth/reset-password`
-   `GET /api/v1/users/me`
-   `PUT /api/v1/users/me`
-   `GET /api/v1/users/{id}`

### Acceptance criteria

-   Registration and login work.
-   Passwords are never stored in plaintext.
-   Refresh-token rotation/revocation works according to the documented
    design.
-   Unverified users cannot publish listings or initiate conversations.
-   Public profiles do not reveal private account data.
-   Rate limits work.
-   Authentication and profile tests pass.

------------------------------------------------------------------------

## Phase 4 --- Device catalogue

### Objective

Build a reusable catalogue supporting all smartphone manufacturers.

### Tasks

1.  Implement brand CRUD for administrators.
2.  Implement model CRUD for administrators.
3.  Implement public brand listing.
4.  Implement model search by brand/name.
5.  Implement pagination.
6.  Implement model suggestions from users.
7.  Implement admin approval/rejection of suggested models.
8.  Prevent duplicate brands and duplicate models within a brand.
9.  Seed representative brands and models.
10. Add tests for catalogue search and duplicate prevention.

### API endpoints

-   `GET /api/v1/devices/brands`
-   `GET /api/v1/devices/models`
-   `GET /api/v1/devices/models/{id}`
-   `POST /api/v1/devices/suggestions`
-   `GET /api/v1/admin/device-suggestions`
-   `POST /api/v1/admin/device-suggestions/{id}/approve`
-   `POST /api/v1/admin/device-suggestions/{id}/reject`

### Acceptance criteria

-   Users can search available brands and models.
-   The catalogue is not limited to Apple devices.
-   Admins can maintain catalogue data.
-   Missing models can be suggested.
-   Duplicate records are prevented.
-   Public catalogue endpoints are paginated where needed.

------------------------------------------------------------------------

## Phase 5 --- Listing management and image storage

### Objective

Allow eligible users to publish and manage smartphone listings.

### Tasks

1.  Implement create-listing command and validation.
2.  Implement listing details query.
3.  Implement update-listing workflow with ownership checks.
4.  Implement pause/resume workflow.
5.  Implement remove/delete workflow using appropriate
    soft-delete/status rules.
6.  Implement sell-only, swap-only and swap-or-sell intents.
7.  Implement asking price validation.
8.  Implement listing specifications.
9.  Implement multiple listing images.
10. Integrate Cloudinary through an application abstraction.
11. Validate upload size, file type and content.
12. Ensure image deletion/cleanup is handled safely.
13. Implement listing status transitions.
14. Implement user listing history.
15. Add tests for ownership, validation and listing state transitions.

### API endpoints

-   `POST /api/v1/listings`
-   `GET /api/v1/listings`
-   `GET /api/v1/listings/{id}`
-   `PUT /api/v1/listings/{id}`
-   `DELETE /api/v1/listings/{id}`
-   `PATCH /api/v1/listings/{id}/status`
-   `GET /api/v1/users/me/listings`
-   `POST /api/v1/listings/{id}/images`
-   `DELETE /api/v1/listings/{id}/images/{imageId}`

### Listing rules

-   Only the owner can edit or remove a listing.
-   Only phone-verified users with an active subscription can publish.
-   Draft creation may be allowed without an active subscription, but
    publication must be blocked. Choose and document the behaviour.
-   Sell-only listings cannot have swap preferences.
-   Swap-only listings must have at least one desired-device preference
    before publication.
-   Swap-or-sell listings may have an asking price and swap preferences.
-   Asking price is required for sell-only listings.
-   An inactive or suspended listing must not appear in public
    discovery.
-   Users cannot alter another user's listing by changing an ID in the
    request.

### Acceptance criteria

-   Users can create, edit and manage listings.
-   All three listing intentions work.
-   Image uploads are stored in Cloudinary, not as database blobs.
-   Listing ownership is enforced.
-   Invalid listing states are rejected.
-   Listing tests pass.

------------------------------------------------------------------------

## Phase 6 --- Swap preferences and matching engine

### Objective

Allow users to define what they want and discover compatible swap
partners.

### Tasks

1.  Implement add/update/remove swap preferences.
2.  Validate desired device catalogue references.
3.  Store storage and condition preferences.
4.  Store maximum top-up the owner is willing to add.
5.  Store expected amount the owner wants to receive.
6.  Implement direct-match detection.
7.  Implement one-way potential-match detection.
8.  Implement a compatibility score with documented inputs.
9.  Exclude the listing owner from their own matches.
10. Exclude inactive, suspended, sold and swapped listings.
11. Exclude blocked relationships.
12. Exclude incompatible listing intentions.
13. Avoid returning duplicate matches.
14. Add pagination and ordering.
15. Consider caching only after correctness is established.
16. Add unit tests with realistic swap scenarios.

### Match categories

-   `DirectMatch`: each user wants the other's device.
-   `PotentialMatch`: one user's preference matches the other's device,
    but reciprocal interest is not confirmed.
-   `PreferenceMatch`: model is acceptable, but storage/condition/top-up
    terms may need negotiation.

### Matching rules

-   A sell-only listing cannot participate in a swap match.
-   A swap-only listing cannot be treated as an outright sale.
-   A swap-or-sell listing may appear in either relevant discovery path.
-   A model match does not mean the swap is guaranteed.
-   Top-up expectations are directional and must not be confused.
-   Matching must use active listings only.
-   Do not expose private information in match results.

### API endpoints

-   `POST /api/v1/listings/{id}/preferences`
-   `PUT /api/v1/preferences/{id}`
-   `DELETE /api/v1/preferences/{id}`
-   `GET /api/v1/matches`
-   `GET /api/v1/listings/{id}/matches`

### Acceptance criteria

-   Direct matches are detected correctly.
-   One-way matches are distinguished from direct matches.
-   Top-up direction is correct.
-   Inactive and blocked listings are excluded.
-   Matching logic is unit tested with edge cases.
-   Match results are paginated.

------------------------------------------------------------------------

## Phase 7 --- Subscription and Paystack integration

### Objective

Implement monthly subscription billing and enforce subscription
privileges.

### Tasks

1.  Implement subscription plans.
2.  Seed a configurable 30-day plan.
3.  Implement current-subscription query.
4.  Implement Paystack transaction initialization.
5.  Implement server-side transaction verification.
6.  Implement signed webhook verification.
7.  Implement webhook idempotency.
8.  Implement payment transaction persistence.
9.  Activate subscriptions only after verified successful payment.
10. Implement renewal/extension rules.
11. Implement subscription expiry processing with Hangfire.
12. Deactivate listings when subscription expires.
13. Preserve existing listings and conversations.
14. Restore eligible listings after renewal.
15. Implement subscription cancellation/renewal preference if recurring
    billing is supported.
16. Implement payment failure handling.
17. Add tests for duplicate webhooks, failed payments, expiry and
    renewal.

### API endpoints

-   `GET /api/v1/subscriptions/plans`
-   `GET /api/v1/subscriptions/me`
-   `POST /api/v1/subscriptions/initialize`
-   `POST /api/v1/subscriptions/verify`
-   `POST /api/v1/subscriptions/cancel-renewal` (only if recurring
    billing is implemented)
-   `POST /api/v1/webhooks/paystack`

### Payment security requirements

-   Verify webhook signatures using the raw request body and Paystack's
    documented signature mechanism.
-   Compare verified transaction amount and currency against the
    server-side expected amount.
-   Confirm transaction status with Paystack server-to-server.
-   Ensure the transaction belongs to the expected user and subscription
    attempt.
-   Enforce unique payment references.
-   Process webhooks idempotently.
-   Use database transactions for payment/subscription state changes.
-   Do not log secret keys or sensitive payment data.
-   Do not trust the browser redirect as proof of payment.

### Expiry requirements

When a subscription expires:

-   Change subscription status to Expired.
-   Change eligible active listings to InactiveSubscription.
-   Keep listing records and images.
-   Block new conversation initiation by the expired user.
-   Keep existing conversation history.
-   Allow the user to reply as a recipient.
-   On renewal, restore eligible listings only if they have not been
    removed, sold, swapped or suspended.

### Acceptance criteria

-   Subscription initialization works in Paystack test mode.
-   Successful verified payment activates the subscription.
-   Failed/unverified payment does not activate it.
-   Duplicate webhook delivery does not duplicate activation.
-   Expiry job deactivates listings.
-   Renewal restores eligible listings.
-   Subscription policy is tested at API/application level.

------------------------------------------------------------------------

## Phase 8 --- Conversations, messaging and SignalR

### Objective

Implement secure one-to-one conversations and real-time messaging.

### Tasks

1.  Implement conversation initiation.
2.  Require an active subscription only from the initiator.
3.  Require a confirmed email for initiation. Phone verification is not used as an eligibility gate, per the approved no-OTP decision.
4.  Verify the target user and listing are eligible.
5.  Prevent users from messaging themselves.
6.  Implement participant-based conversation authorization.
7.  Implement conversation history with pagination.
8.  Implement message persistence.
9.  Implement SignalR chat hub.
10. Authenticate SignalR connections.
11. Authorize hub group membership based on conversation participation.
12. Persist messages before broadcasting.
13. Implement unread counts/read markers.
14. Implement message attachment support if included in MVP.
15. Implement blocking behaviour.
16. Implement conversation reporting.
17. Add rate limiting and anti-spam controls.
18. Add integration tests for all subscription combinations.

### Critical authorization matrix

  -----------------------------------------------------------------------
  Initiator         Recipient         New conversation  Recipient reply
  subscription      subscription                        
  ----------------- ----------------- ----------------- -----------------
  Active            Active            Allowed           Allowed

  Active            Expired/none      Allowed           Allowed

  Expired/none      Active            Blocked           Existing
                                                        conversation only

  Expired/none      Expired/none      Blocked           Existing
                                                        conversation only
  -----------------------------------------------------------------------

The recipient's subscription must not be required to receive or reply to
a conversation.

A user whose subscription expires after a conversation starts can still
participate in that existing conversation.

### API endpoints

-   `POST /api/v1/conversations`
-   `GET /api/v1/conversations`
-   `GET /api/v1/conversations/{id}`
-   `GET /api/v1/conversations/{id}/messages`
-   `POST /api/v1/conversations/{id}/messages`
-   `PATCH /api/v1/conversations/{id}/read`
-   `POST /api/v1/conversations/{id}/report`

SignalR hub:

-   `/hubs/chat`

### Acceptance criteria

-   A subscriber can initiate a conversation with a non-subscriber.
-   The non-subscriber can reply.
-   An expired/non-subscriber cannot initiate a new conversation.
-   An expired user can still reply in an existing conversation.
-   Non-participants cannot read or send messages.
-   Messages are persisted before real-time broadcast.
-   Duplicate conversation creation is prevented according to the agreed
    uniqueness rule.
-   SignalR authentication and authorization tests pass.

------------------------------------------------------------------------

## Phase 9 --- Search, discovery and saved listings

**Status: Complete (3 November 2026).** Discovery filters, stable pagination/sorting, private saved listings, and supporting indexes are implemented. Location filtering uses state and city only, as recorded in `DECISIONS.md`.

### Objective

Provide efficient public discovery of active smartphone listings.

### Tasks

1.  Implement paginated listing discovery.
2.  Implement filtering by brand/model.
3.  Implement filtering by storage and condition.
4.  Implement filtering by location.
5.  Implement filtering by listing intention.
6.  Implement price range filters.
7.  Implement sorting by newest and price.
8.  Implement swap availability filters.
9.  Implement saved/favourite listings.
10. Add appropriate database indexes.
11. Prevent inactive listings from appearing.
12. Review query performance and avoid N+1 queries.

### API endpoints

-   `GET /api/v1/listings`
-   `GET /api/v1/listings/search`
-   `POST /api/v1/saved-listings/{listingId}`
-   `DELETE /api/v1/saved-listings/{listingId}`
-   `GET /api/v1/users/me/saved-listings`

### Acceptance criteria

-   Search filters can be combined.
-   Pagination is stable.
-   Only eligible public listings appear.
-   Saved listings are private to the owning user.
-   Query performance is acceptable on a representative seed dataset.

------------------------------------------------------------------------

## Phase 10 --- Notifications and background jobs

**Status: Complete (3 November 2026).** In-app notifications, ownership-scoped read APIs, event idempotency, subscription lifecycle jobs, and an Admin-only Hangfire dashboard are implemented. Email/push delivery remains deferred pending provider selection.

### Objective

Notify users about important platform activity and automate scheduled
work.

### Tasks

1.  Implement notification persistence.
2.  Implement notification listing and read status.
3.  Notify recipients about new messages.
4.  Notify users about relevant matches.
5.  Notify users about successful subscription activation.
6.  Notify users before subscription expiry.
7.  Notify users when a listing is suspended or removed.
8.  Configure Hangfire storage and dashboard security.
9.  Schedule subscription expiry jobs.
10. Schedule expiry reminder jobs.
11. Add retry policies for transient external-service failures.
12. Ensure jobs are idempotent.

### API endpoints

-   `GET /api/v1/notifications`
-   `PATCH /api/v1/notifications/{id}/read`
-   `PATCH /api/v1/notifications/read-all`

### Acceptance criteria

-   Notifications are stored and retrievable.
-   Users can only access their own notifications.
-   Scheduled jobs run as expected.
-   Retried jobs do not duplicate important state changes.
-   Hangfire dashboard is not publicly exposed without authorization.

------------------------------------------------------------------------

## Phase 11 --- Admin and moderation API

**Status: Complete (3 November 2026).** Admin-only user/listing/report/plan operations, read-only payment and subscription inspection, dashboard statistics, disabled-account token enforcement, and persisted audit logging are implemented. Existing device catalogue administration also uses the shared `AdminOnly` policy.

### Objective

Give administrators the tools needed to operate the marketplace safely.

### Tasks

1.  Implement role/policy-based admin authorization.
2.  Implement user search and account suspension.
3.  Implement listing search and moderation.
4.  Implement listing suspension/removal.
5.  Implement report review.
6.  Implement report resolution.
7.  Implement device catalogue administration.
8.  Implement subscription plan administration.
9.  Implement payment transaction inspection.
10. Implement basic platform statistics.
11. Audit important administrative actions.
12. Ensure normal users cannot access admin endpoints.

### Suggested admin endpoints

-   `GET /api/v1/admin/users`
-   `PATCH /api/v1/admin/users/{id}/status`
-   `GET /api/v1/admin/listings`
-   `PATCH /api/v1/admin/listings/{id}/status`
-   `GET /api/v1/admin/reports`
-   `PATCH /api/v1/admin/reports/{id}`
-   `GET /api/v1/admin/subscriptions`
-   `GET /api/v1/admin/payments`
-   `GET /api/v1/admin/dashboard`

### Acceptance criteria

-   Admin endpoints require the correct permission.
-   Every moderation action is audited.
-   Suspended listings are excluded from discovery.
-   Suspended users cannot perform restricted operations.
-   Payment records cannot be edited through ordinary admin update
    endpoints.
-   Authorization tests pass.

------------------------------------------------------------------------

## Phase 12 --- Hardening, observability and production readiness

### Objective

Prepare the backend for a controlled production launch.

### Tasks

1.  Review all authorization rules.
2.  Review subscription bypass possibilities.
3.  Review Paystack webhook security.
4.  Review file upload security.
5.  Review rate limits.
6.  Review database indexes and slow queries.
7.  Add structured logs and correlation IDs.
8.  Add error monitoring integration.
9.  Add health checks for dependencies.
10. Configure database backups.
11. Configure production secrets through environment/secret management.
12. Configure HTTPS and secure headers.
13. Review CORS configuration for the future frontend origin.
14. Configure database migration deployment strategy.
15. Add API documentation.
16. Add integration tests for critical user journeys.
17. Run load tests on listing discovery and messaging endpoints.
18. Prepare a deployment and rollback guide.
19. Complete a security and privacy review.
20. Verify terms, privacy and platform disclaimers have been reviewed by
    qualified Nigerian legal counsel before launch.

### Critical end-to-end test scenarios

-   Register, verify email, subscribe, publish a listing. Phone verification
    is not part of this journey under the approved no-phone-OTP decision.
-   Search and view a listing.
-   Create swap preferences and discover a direct match.
-   Subscriber initiates chat with a free recipient.
-   Free recipient replies.
-   Subscription expires while a conversation is active.
-   Expired user cannot initiate another conversation.
-   Expired user can still reply to the existing conversation.
-   Renew subscription and restore eligible listings.
-   Paystack sends the same webhook more than once.
-   User attempts to access another user's listing or conversation.
-   User blocks another user.
-   Admin suspends a fraudulent listing.

### Acceptance criteria

-   All critical end-to-end tests pass.
-   No known critical authorization vulnerabilities remain.
-   Payment processing is idempotent.
-   Production configuration contains no committed secrets.
-   Database backup and recovery procedures are documented.
-   Deployment and rollback steps are documented.

------------------------------------------------------------------------

# 7. API design standards

Apply these conventions consistently.

## 7.1 Response handling

Use consistent response structures for successful responses and
validation errors. Avoid wrapping every response in unnecessary nested
objects.

Use appropriate status codes:

-   `200 OK` --- successful retrieval/update.
-   `201 Created` --- successful resource creation.
-   `204 No Content` --- successful operation with no response body.
-   `400 Bad Request` --- invalid request.
-   `401 Unauthorized` --- missing/invalid authentication.
-   `403 Forbidden` --- authenticated but not permitted.
-   `404 Not Found` --- resource not found or not visible.
-   `409 Conflict` --- duplicate/conflicting operation.
-   `422 Unprocessable Entity` --- domain validation failure, if this
    convention is adopted consistently.
-   `429 Too Many Requests` --- rate limit exceeded.

Use Problem Details (`application/problem+json`) or one documented
equivalent for errors.

## 7.2 Pagination

Use a consistent pagination contract, for example:

-   `page`
-   `pageSize`
-   `totalCount`
-   `items`

Set a sensible maximum page size.

## 7.3 Validation

-   Validate request shape at the API/application boundary.
-   Enforce business invariants in Domain/Application.
-   Never rely only on frontend validation.
-   Return field-level validation errors where practical.

## 7.4 API documentation

Maintain Swagger/OpenAPI documentation for:

-   Authentication requirements.
-   Request and response models.
-   Query filters.
-   Pagination.
-   Error responses.
-   SignalR connection requirements.
-   Webhook behaviour.

------------------------------------------------------------------------

# 8. Security and privacy baseline

The agent must not treat the platform's intermediary business model as a
reason to ignore security.

Implement:

-   Strong authentication and authorization.
-   Resource ownership checks.
-   Subscription entitlement checks on the server.
-   Confirmed email for protected messaging actions; phone verification is not an eligibility gate under the approved no-OTP decision.
-   Rate limits for authentication, OTP, chat initiation and messaging.
-   Safe image upload validation.
-   Paystack webhook signature verification.
-   Payment idempotency.
-   Protection against mass assignment.
-   Protection against insecure direct object references.
-   Secure secret management.
-   Audit trails for financial and moderation actions.
-   Data minimisation in public profiles.
-   Account blocking and reporting.
-   Appropriate retention and deletion policies.

Do not publish full IMEI or serial numbers. If the product later
collects these for a verification workflow, keep them private, restrict
access and obtain appropriate legal/privacy advice.

The platform should clearly tell users that device condition, ownership,
payment, inspection and logistics are independently agreed between
users. Do not claim that iSwaps verifies or guarantees a device unless a
real verification service is introduced.

------------------------------------------------------------------------

# 9. Technical decisions that must be documented

The agent may recommend options but must not silently make important
product decisions.

Record the selected option in `DECISIONS.md`.

1.  **Authentication transport:** JWT bearer tokens versus secure
    cookie-based authentication for the future web client.
2.  **Refresh token storage:** database-backed hashed refresh tokens,
    rotation and revocation strategy.
3.  **SMS provider:** select a Nigeria-supported OTP provider after
    checking current availability and pricing.
4.  **Email provider:** select an email delivery provider and configure
    templates.
5.  **Cloudinary upload strategy:** backend-mediated uploads versus
    signed direct uploads.
6.  **Subscription pricing:** confirm launch price before production.
7.  **Listing limit:** proposed initial limit is three active listings
    per subscriber; confirm before enforcement.
8.  **Renewal:** manual renewal or automatic recurring billing with
    explicit user consent.
9.  **Conversation uniqueness:** one conversation per user pair or one
    per user pair plus listing context.
10. **Listing expiry:** subscription-linked visibility versus a separate
    listing expiry duration.
11. **Custom device models:** admin approval workflow and catalogue
    ownership.
12. **Location precision:** state/city only for MVP; do not collect
    precise location unless a feature requires it.

When a decision is required to continue, the agent should present the
options, explain the implications briefly and wait for approval.

------------------------------------------------------------------------

# 10. Definition of done

The backend is ready for frontend development only when:

-   All planned backend phases are completed or explicitly deferred.
-   Solution builds cleanly.
-   Automated tests pass.
-   Database migrations are reproducible.
-   Authentication and profile APIs work.
-   Device catalogue works across brands.
-   Listing creation and management work.
-   Swap preferences and matching work.
-   Paystack subscription flow works in test mode.
-   Subscription expiry and renewal work.
-   Subscription rules are enforced server-side.
-   SignalR messaging works securely.
-   Recipients can reply without subscriptions.
-   Search and discovery work.
-   Admin moderation APIs work.
-   API documentation is available.
-   Environment setup is documented.
-   Critical end-to-end tests pass.
-   No known critical security issues remain.
-   `IMPLEMENTATION_STATUS.md` accurately reflects the completed work.

------------------------------------------------------------------------

# 11. Required agent progress report format

At the end of every phase, update `IMPLEMENTATION_STATUS.md` using this
format:

``` markdown
# iSwaps Backend Implementation Status

## Current phase
Phase X — [Name]

## Status
Not started / In progress / Blocked / Completed

## Completed work
- ...

## Files created
- ...

## Files modified
- ...

## Database changes
- ...

## API endpoints added
- ...

## Tests
- Command:
- Result:
- Failed tests (if any):

## Outstanding issues
- ...

## Decisions required
- ...

## Next phase
Phase X+1 — [Name]
```

The agent must not mark a phase completed until its acceptance criteria
have been verified.

------------------------------------------------------------------------

# 12. First instruction to the coding agent

**Start with Phase 0 only.**

Inspect the existing workspace and report:

1.  Current repository structure.
2.  Installed .NET SDK version.
3.  Existing solution/projects, if any.
4.  Existing database configuration.
5.  Existing packages and architecture boundaries.
6.  Any reusable implementation.
7.  Conflicts or missing information.
8.  A safe execution plan for Phase 1.

Do not implement the frontend. Do not begin Phase 1 until the Phase 0
inspection report is complete and any blocking questions are resolved.

**Product owner approval is required before changing confirmed product
decisions or introducing additional paid transaction services.**
