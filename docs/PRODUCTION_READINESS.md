# Production readiness and operations

This guide covers the deployment controls the API can provide without choosing a hosting, monitoring, email, or backup vendor. Completing this guide does not by itself mean the service is production-ready; deployment-specific launch gates are listed at the end.

## Host, CORS, HTTPS, and proxy configuration

- Set `AllowedHosts` to the exact API host name(s) in each deployed environment. The checked-in default permits only `localhost` and `127.0.0.1`; non-Development startup fails if the value remains local-only or contains the global `*` wildcard.
- Set `CORS_ALLOWED_ORIGINS` to a comma-separated list of exact HTTPS frontend origins, including any non-default port, for example `https://app.example.com`. Non-Development startup rejects HTTP origins. Do not include paths, wildcards, or trailing route segments. An empty value disables cross-origin browser access. The API does not enable cookie credentials.
- HTTPS redirection and HSTS are enabled outside Development. Terminate TLS at the hosting platform or trusted reverse proxy and keep the API-to-proxy connection private and protected.
- If a reverse proxy forwards requests, configure only the immediate trusted proxy IPs with `ForwardedHeaders__KnownProxies__0`, `ForwardedHeaders__KnownProxies__1`, etc. Forwarded `X-Forwarded-For` and `X-Forwarded-Proto` headers are ignored unless a known proxy is configured. Do not trust arbitrary client-supplied forwarding headers.
- Responses include an API-generated `X-Correlation-ID`, JSON log scope correlation, and baseline content-type, framing, referrer, and permissions headers.

## Secrets and data protection

Inject secrets from the deployment platform's secret manager; do not commit `.env` files or put secrets in container images, logs, build output, or command history. Use unique, high-entropy credentials per environment. Rotate any credential that has been exposed.

Production configuration includes the database connection string, JWT issuer/audience/signing key, Paystack credentials when payments are enabled, Cloudinary credentials when image uploads are enabled, and an email delivery provider before account email workflows are enabled. Restrict each secret to the service that needs it.

When recurring Paystack billing is enabled, persist `DATA_PROTECTION_KEYS_PATH` on durable, access-restricted storage shared by all API instances. Losing this key ring can prevent decrypting stored provider cancellation tokens.

## Health checks and monitoring

- `GET /health/live` is a process liveness check and intentionally does not probe dependencies.
- `GET /health/ready` checks PostgreSQL connectivity and returns non-healthy when the database is unavailable.
- Alert on readiness failures, sustained HTTP 5xx/429 rates, latency, background-job failures, and database capacity. Keep logs structured and use the response correlation ID to join API logs with a user-reported request.
- Do not log access tokens, passwords, reset/verification tokens, payment secrets, webhook bodies, or unnecessary personal data.
- An external error-monitoring provider is not integrated yet. Select an approved provider, configure data scrubbing and retention, and verify alert delivery before launch. The readiness check does not verify Paystack, Cloudinary, email, or Hangfire availability.

## Rate limits and multiple instances

Authentication/recovery policies and conversation limits currently use in-process limiters. Their counters are not shared across replicas and reset when an instance restarts. Forwarding headers are trusted only from configured proxy IPs, so IP-based policies use the resolved client address only after that setup is correct.

Before deploying multiple API replicas, choose and load-test a distributed rate-limit store/strategy, including outage behavior and per-user/IP partitioning. Do not describe the current limits as cluster-wide protection.

## Database backup and recovery

Backup storage/service and retention policy must be selected by the deployment owner. Use encrypted backups in a separate access-controlled failure domain, set retention to meet the product's recovery-point objective, and alert on backup failures. Do not store production backups on the API host alone.

For PostgreSQL, a custom-format logical backup can be taken with `pg_dump`; retrieve credentials through the secret manager rather than putting them in shell history:

```powershell
$env:PGPASSWORD = "<retrieve from secret manager>"
pg_dump --format=custom --no-owner --file="C:\secure-backups\iswaps-<timestamp>.dump" --dbname="host=<db-host> port=5432 dbname=<db-name> user=<db-user>"
Remove-Item Env:\PGPASSWORD
```

Restore a backup into an isolated recovery database first, using `pg_restore`, and validate schema, row counts, and critical user/payment records before any production recovery. Rehearse recovery and record measured recovery time. A successful backup job is not proof that a restore works.

## Database migration and deployment strategy

The API does not automatically apply EF Core migrations at startup. Apply reviewed schema changes as a separate deployment step using a restricted migration identity, before deploying code that requires the new schema. Generate a migration bundle from the API directory:

```powershell
New-Item -ItemType Directory -Force artifacts | Out-Null
dotnet tool run dotnet-ef migrations bundle --project src\ISwaps.Infrastructure\ISwaps.Infrastructure.csproj --startup-project src\ISwaps.API\ISwaps.API.csproj --output artifacts\iswaps-migrations.exe
```

Store and run the bundle as a protected deployment artifact, supplying `ConnectionStrings__Database` (or the supported `POSTGRES_*` settings) through the deployment secret mechanism. Do not put the connection in command-line arguments or check the bundle or connection secret into source control.

Use backward-compatible expand/contract migrations when old and new API versions may overlap: add nullable columns/tables first, deploy compatible code, backfill if needed, and remove obsolete schema only in a later release. Review generated SQL and migration locking/runtime before production execution.

## Deployment and rollback

1. Build and test the exact immutable API artifact; verify its configuration has no development secrets or Development environment setting.
2. Confirm database backup freshness and a successful recent restore rehearsal.
3. Generate and review pending migrations; apply them with the migration identity before rolling out dependent API code.
4. Deploy the API, verify `/health/live`, `/health/ready`, the expected host/CORS behavior, payment webhook delivery, and critical user journeys.
5. Monitor errors, latency, readiness, job failures, and database health while increasing traffic.
6. If the API release is unhealthy, roll application instances back to the previous compatible artifact. Do not automatically reverse database migrations: prefer a forward-fix migration. Restoring a backup can discard writes made after that backup and requires an explicit recovery decision.

Document deployment-specific operator access, artifact locations, rollback owner, maintenance/traffic controls, and escalation contacts in the hosting runbook before launch.

## Launch gates still requiring deployment or product decisions

- Select and verify external error monitoring and alerting.
- Select backup storage/retention and establish an RPO/RTO; perform and record a restore drill.
- Select distributed rate limiting before multi-instance operation.
- Configure real production hostnames, CORS origins, TLS termination, and trusted proxy IPs.
- Configure SMTP credentials, verified sender domain and frontend URL for email delivery; also configure Paystack and Cloudinary credentials/presets as applicable, and shared durable Data Protection keys for recurring billing.
- Run representative load tests against listing discovery and messaging with production-like data and infrastructure; record capacity and bottlenecks.
- Complete the security/privacy review and obtain qualified Nigerian legal review of terms, privacy notices, and platform disclaimers.
- The implementation plan's phone-verification test step conflicts with the approved no-phone-OTP product decision. The intended journey is email confirmation followed by subscription and listing publication; no phone OTP should be introduced without changing that decision.
