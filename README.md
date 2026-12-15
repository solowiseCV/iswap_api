# iSwaps Backend

The backend is an ASP.NET Core .NET 8 modular monolith. It exposes the API only; frontend work is out of scope.

## Prerequisites

- .NET 8 SDK
- PostgreSQL for readiness/database checks

The repository pins the .NET 8 SDK feature band in `global.json`.

## Local setup

1. Configure a local PostgreSQL database and login matching the `POSTGRES_*` values in the backend `.env` file.
2. The API loads the backend `.env` automatically in Development. `.env` is ignored by Git; do not commit it. The API can also use a `ConnectionStrings__Database` environment variable or .NET user secret, which takes precedence over the `POSTGRES_*` values:

   ```powershell
   dotnet user-secrets set "ConnectionStrings:Database" "Host=localhost;Port=5432;Database=<database>;Username=<role>;Password=<password>" --project src\ISwaps.API
   ```

3. Build and test:

   ```powershell
   dotnet tool restore
   dotnet build ISwaps.sln
   dotnet test ISwaps.sln
   ```

4. Apply database migrations:

   ```powershell
   dotnet tool run dotnet-ef database update --project src\ISwaps.Infrastructure\ISwaps.Infrastructure.csproj --startup-project src\ISwaps.API\ISwaps.API.csproj
   ```

5. Run the API:

   ```powershell
   dotnet run --project src\ISwaps.API
   ```

In Development, Swagger UI is available at `http://localhost:5009/swagger` when using the included `http` launch profile.

## Render deployment

The repository includes [render.yaml](../render.yaml), an API Dockerfile, and a Next.js Dockerfile for automatic blueprint deployments.

1. Push the repository to GitHub and create a Render Blueprint from the repository.
2. When prompted, set `DATABASE_URL` to the Render PostgreSQL external or internal connection URL as a secret environment variable.
3. Keep `JWT_SIGNING_KEY` and `SESSION_COOKIE_SECRET` as generated secrets; never set them to committed values.
4. Update `AllowedHosts`, `CORS_ALLOWED_ORIGINS`, `FRONTEND_BASE_URL`, `JWT_ISSUER`, `API_BASE_URL`, and `PAYSTACK_CALLBACK_URL` if the Render service names or custom domains differ.
5. Add SMTP, Cloudinary, and Paystack variables only before enabling those integrations.
6. Render runs the EF migration bundle through `preDeployCommand` before starting the API.

The API Docker image also enforces the production environment and listens on port `10000`. The Next.js Docker image runs the standalone server on the same internal Render port.

## Health endpoints

- `GET /health/live` reports whether the API process is running.
- `GET /health/ready` checks configured dependencies, including PostgreSQL. It returns `Unhealthy` when the database connection string is missing or the database cannot be reached.

The `.env` database settings configure the API connection; they do not create a PostgreSQL role or database. A random development JWT signing key is stored in the ignored local `.env`; use a separate managed secret in each deployed environment.

## Architecture

- `ISwaps.Domain` has no application, infrastructure, or framework dependencies.
- `ISwaps.Application` references only `ISwaps.Domain`.
- `ISwaps.Infrastructure` implements persistence and references `Application` and `Domain`.
- `ISwaps.API` composes `Application` and `Infrastructure`.
- `ISwaps.Application.Tests` verifies key dependency boundaries.
- HTTP APIs use thin ASP.NET Core controllers that validate and translate HTTP requests/responses while delegating account workflows to application services.

The API uses JSON console logging, Problem Details for unhandled errors and status-code responses, and development-only Swagger.

See [docs/DATA_MODEL.md](docs/DATA_MODEL.md) for the current schema, constraints, seed data, and migration details.
See [docs/PRODUCTION_READINESS.md](docs/PRODUCTION_READINESS.md) for production host/CORS/HTTPS configuration, secrets, health monitoring, backups, migrations, deployment, rollback, and remaining launch gates.

## Device catalogue administration

Public clients can search active brands and models using the paginated device catalogue endpoints. Authenticated users can submit model suggestions; suggestions enter the approved catalogue only after an administrator approves them.

Brand/model maintenance and suggestion review require the ASP.NET Identity `Admin` role. The `DeviceCatalogueAdminRole` migration seeds this role. To bootstrap the first administrator, set `ADMIN_BOOTSTRAP_EMAIL` in the deployment environment (or the ignored local `.env`) to the address of an existing, email-confirmed account, apply migrations, and restart the API. If the account does not exist or is not yet email-confirmed, the API logs a warning and skips assignment; restart after the account is confirmed. Sign in again after role assignment to receive a JWT with the Admin role claim. There is no public role-promotion endpoint.

## Email delivery

Configure an SMTP relay to send real verification and password-reset emails. When SMTP settings are present, the SMTP sender is used in both Development and production. Email verification messages contain a six-digit code (not a link); password-reset messages contain a link back to the frontend. In Development only, when SMTP settings are not present, the development sender logs the verification code or password-reset token for local manual testing. Production without SMTP remains unconfigured and account email operations fail; do not expose development codes or tokens in production.

Set these values in the ignored local `.env` or deployment environment. Keep credentials in a secret manager in deployed environments:

```dotenv
EMAIL_SMTP_HOST=smtp.resend.com
EMAIL_SMTP_PORT=587
EMAIL_SMTP_ENABLE_SSL=true
EMAIL_SMTP_USERNAME=your-smtp-username
EMAIL_SMTP_PASSWORD=your-smtp-password
EMAIL_FROM_ADDRESS=accounts@example.com
EMAIL_FROM_NAME=iSwaps
FRONTEND_BASE_URL=https://www.example.com
```

`EMAIL_SMTP_USERNAME` and `EMAIL_SMTP_PASSWORD` must be provided together; they may both be omitted for a relay that authenticates by network policy. The default port is 587 with STARTTLS enabled. `FRONTEND_BASE_URL` must be the absolute public origin of the frontend; the sender builds `/reset-password` links from that origin. Verification codes are six digits and expire according to the email token provider's validity window. Verify domain ownership and configure SPF, DKIM, and DMARC with the selected mail provider before production use. If sending fails, the API request returns an error; check the API logs and provider delivery logs.

The SMTP sender uses STARTTLS, so use port 587; implicit TLS on port 465 is not supported. In Development, `EMAIL_LOG_VERIFICATION_CODE=true` also prints sent verification codes to the API terminal for testing. The API refuses to start with this option enabled outside Development; keep it disabled in production.

Phone numbers are optional profile data and are not verified or used to gate listing or conversation access, per the product-owner decision. Public profiles never return phone numbers or email addresses.

## Listings and image storage

Users with confirmed email can create drafts without a subscription. Publishing requires an active subscription; a user may have at most three active listings, and each published listing expires with the subscription. Phone verification is not required.

To enable image uploads, configure `CLOUDINARY_CLOUD_NAME`, `CLOUDINARY_API_KEY`, `CLOUDINARY_API_SECRET`, and `CLOUDINARY_LISTING_UPLOAD_PRESET` in local Development environment variables or the ignored `.env`. The local example uses the preset name `iswaps-listings-signed`; create a **signed** upload preset with that exact name in Cloudinary and restrict it to JPEG, PNG, and WebP files with a 10 MB maximum file size. The API returns a listing-bound signed upload; clients upload directly to Cloudinary, then submit the response metadata to the API for server-side verification. Each listing may contain at most eight images. No Cloudinary credentials are needed to run tests.

See [src/ISwaps.API/Listings.http](src/ISwaps.API/Listings.http) for request examples.

Public discovery supports combined brand/model, state/city, intent, condition, storage, price-range, and swap-availability filters, with stable newest or price ordering. Location filtering uses state and city only. Signed-in users can save currently public listings and privately page through saved listings; unavailable listings are hidden from discovery and saved-list responses.

Listing create/update and listing responses also support structured `conditionDisclosure` data: fault-check status and categorized faults, repair-history status and categorized repair entries, and included-accessory selections. Existing listings are migrated as `NotFullyChecked` / `Unknown`; older clients that omit the object preserve existing disclosures on update and receive the unknown defaults for new drafts. New clients should submit the structured object rather than placing condition facts in `description`. See [src/ISwaps.API/Listings.http](src/ISwaps.API/Listings.http) for payload examples.

## Swap preferences and matching

Authenticated listing owners can add, update, and remove swap preferences. Preferences may specify an active desired brand and/or model, storage, minimum condition, and directional cash terms. Match endpoints return paginated, de-duplicated active listings for either the signed-in user's listings or one owned listing. Candidates are excluded when either user has blocked the other, and match responses do not include owner contact details.

Matching classifies reciprocal exact-model matches with compatible terms as `DirectMatch`, other reciprocal interest as `PreferenceMatch`, and one-way interest in either direction as `PotentialMatch`. Compatibility scores and their inputs are documented in [docs/DATA_MODEL.md](docs/DATA_MODEL.md).

See [src/ISwaps.API/SwapMatching.http](src/ISwaps.API/SwapMatching.http) for preference and match request examples.

## Subscriptions and Paystack

The API seeds an active 30-day plan at **NGN 1,500** (150,000 kobo). Override the amount with `SUBSCRIPTION_PLAN_AMOUNT_KOBO`; the configured value is reconciled into the plan table at startup. Set `PAYSTACK_SECRET_KEY` and, for browser checkout, optionally `PAYSTACK_CALLBACK_URL`. Never commit or share the secret key.

Create a Paystack recurring plan in the dashboard with the same NGN amount and 30-day interval, then set its plan code in `PAYSTACK_PLAN_CODE`. Automatic renewal is used only when the user explicitly sends `consentToAutoRenew: true`; otherwise checkout is one-time. Configure the Paystack webhook URL as `https://<api-host>/api/v1/webhooks/paystack`. The API validates the raw-body HMAC-SHA512 signature and then verifies successful transactions directly with Paystack before activating or extending access.

If automatic renewal is enabled, set `DATA_PROTECTION_KEYS_PATH` to a durable, access-restricted key-ring directory. All API instances handling the same account must share that persistent key ring so the stored protected Paystack cancellation token can be decrypted after restarts. Renewal cancellation disables future Paystack charges but does not shorten the paid period.

Subscription expiry processing runs every five minutes through Hangfire with PostgreSQL storage in non-Development environments. Expiry reminders are queued every six hours for subscriptions ending within the next three days. Background jobs retry up to five times; notification event keys and state checks make retries idempotent. The Hangfire dashboard is available at `/hangfire` only to authenticated users with the `Admin` role. To enable the worker locally, set `HANGFIRE_ENABLED=true`. Apply migrations before starting the API:

```powershell
dotnet tool run dotnet-ef database update --project src\ISwaps.Infrastructure\ISwaps.Infrastructure.csproj --startup-project src\ISwaps.API\ISwaps.API.csproj
```

See [src/ISwaps.API/Subscriptions.http](src/ISwaps.API/Subscriptions.http) for request examples.

## Notifications

The API persists in-app notifications for messages, relevant swap matches, listing publication/suspension/removal, subscription activation, upcoming expiry, and expiry. Signed-in users can page their own notifications, mark one or all as read, and see an unread count. Email and push delivery remain deferred until a production provider is selected.

See [src/ISwaps.API/Notifications.http](src/ISwaps.API/Notifications.http) for request examples.

## Admin and moderation

Administrative routes use the `AdminOnly` authorization policy backed by the ASP.NET Identity `Admin` role. Configure `ADMIN_BOOTSTRAP_EMAIL` as described above; an existing, email-confirmed account must sign in again after promotion to receive an Admin-role JWT. Disabled accounts are rejected during JWT validation, and disabling an account also revokes its outstanding refresh tokens.

Administrators can search accounts and listings, disable/re-enable accounts, suspend/remove listings, review and resolve reports, inspect subscriptions and read-only payment transactions, manage subscription plans, and view dashboard statistics. Each account, listing, report, and plan mutation stores an audit entry with the acting administrator and required reason in the same database save. Audit entries are available through `GET /api/v1/admin/audit-logs`. Payments have no admin update endpoint.

See [src/ISwaps.API/AdminModeration.http](src/ISwaps.API/AdminModeration.http) for request examples. Apply the `AdminModerationAudit` migration before starting the API.

## Conversations and messaging

Only the initiating user needs a current subscription to start a conversation with the owner of an active listing; either participant can reply in an existing conversation even after their subscription expires. Both accounts must have confirmed email. Phone verification is not used. Conversations are unique per participant pair and listing, and only participants can view history or send messages.

Messages are text-only for the MVP and are persisted before SignalR publication. Clients connect to `/hubs/chat` with the JWT bearer token, invoke `JoinConversation(conversationId)` before receiving `ReceiveMessage` events, and may invoke `SendMessage(conversationId, body)` or the HTTP message endpoint. A block prevents new conversations and message delivery in existing conversations, while preserving readable history. The REST API supports unread counts, read markers, reporting and blocking.

Chat initiation is limited to five attempts per user per 15 minutes, message sends to 30 per user per minute, and reports to three per user per hour. These in-memory limits apply per API instance; deployments with multiple instances should use a shared distributed rate limiter.

See [src/ISwaps.API/Conversations.http](src/ISwaps.API/Conversations.http) for API examples and SignalR usage.
