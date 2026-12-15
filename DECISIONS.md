# iSwaps Backend Decisions

This log records approved decisions and choices that must be resolved. No unapproved product decisions have been made.

## Confirmed by the implementation plan

| Area | Confirmed decision |
|---|---|
| Architecture | Modular monolith using Clean Architecture |
| Framework | ASP.NET Core on .NET 8 |
| Persistence | PostgreSQL with Entity Framework Core |
| Application patterns | CQRS and MediatR where useful |
| Real-time messaging | SignalR |
| Subscription payments | Paystack |
| Image storage | Cloudinary |
| Background jobs | Hangfire |
| Initial delivery | Backend API and supporting services only |

## Approved decisions

| Decision | Approved option | Date |
|---|---|---|
| Conversation uniqueness | One conversation per participant pair per listing context | 2 November 2026 |
| Authentication transport | JWT bearer access tokens for the API | 2 November 2026 |
| Refresh tokens | Store token hashes in PostgreSQL; rotate on refresh; revoke on logout and token reuse | 2 November 2026 |
| Phone verification | Phone number is optional and is never verified or required as an eligibility gate; omit OTP workflow | 2 November 2026 |
| Email delivery | Development-only fake sender for verification and password-reset flows; production provider remains deferred | 2 November 2026 |
| Catalogue administration | Protect brand/model maintenance and suggestion review with the ASP.NET Identity `Admin` role; seed the role and grant it to a configured, existing, email-confirmed bootstrap account | 3 November 2026 |
| Device model suggestions | Suggestions remain pending until an administrator approves or rejects them; approval adds or links the model in the catalogue | 3 November 2026 |
| Listing drafts and eligibility | Users may create and edit drafts without a subscription. Publishing requires an active subscription; phone verification is not required, consistent with the previously approved no-OTP policy | 3 November 2026 |
| Active listing limit | Limit each user to three concurrently active listings | 3 November 2026 |
| Listing expiry | Published listings expire with the active subscription and are excluded from public discovery after its end time | 3 November 2026 |
| Cloudinary upload strategy | Use signed direct uploads. Restrict uploads to JPEG/PNG/WebP, 10 MB per image, and 8 images per listing; verify Cloudinary's signed upload response before attaching an asset | 3 November 2026 |
| Subscription price | Set the configurable 30-day plan to NGN 1,500 (150,000 kobo) by default; production price remains configurable | 3 November 2026 |
| Subscription renewal | Use Paystack recurring plans only after explicit user consent; cancellation stops future renewal without shortening the paid period | 3 November 2026 |
| Conversation eligibility | Only the initiating user needs a currently active subscription; confirmed email is required and phone verification is not used | 3 November 2026 |
| Blocking behavior | A block prevents new conversations and all new messages in existing conversations in either direction; existing history remains readable | 3 November 2026 |
| Message attachments | Text-only messaging for MVP; attachment upload support is deferred | 3 November 2026 |
| Discovery location precision | Search by the listing's existing state and city fields only; do not collect more precise location data for the MVP | 3 November 2026 |
| Listing condition disclosure | Store faults, repair history, and included accessories as structured listing data. Existing rows map to incomplete/unknown; clients should not infer that they are fault-free. | 4 November 2026 |

## Pending decisions

Resolve each decision before implementing the phase that depends on it. Do not treat proposed options as approved.

| Decision | Options / constraint | Resolve by |
|---|---|---|
| Email provider | Select a production provider and configure delivery/templates | Before production email delivery |

## Local development database access

**Status:** Verified. The API loads the local `.env` in Development, authenticated to PostgreSQL, and passed readiness against the configured `ISwapDb` development database.

Keep local credentials in ignored `.env` files, .NET user secrets, or environment variables; never add them to tracked configuration or share them in chat. Rotate any credential that has been exposed. The development JWT signing key must be generated randomly and must never be reused in production.
