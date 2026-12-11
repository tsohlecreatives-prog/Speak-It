# 0016 — Client demo on Fly.io

- Status: accepted
- Date: 2026-12-10

## Context

The client needs to see the platform online before Stage 1b (production hosting on Azure, South Africa North) is
done. Vercel, Cloudflare Workers and Supabase were considered, but none of them can run the API: it is a long-running
.NET process that also runs Hangfire (trial timers) and the outbox worker. A host that runs one always-on Docker
container can.

## Decision

- **Fly.io runs the client demo**, from the production `Dockerfile` at the repository root (chiselled `-extra`
  runtime, settled decision 2) and `fly.toml`. Region `jnb` (Johannesburg). Azure stays the production plan.
- **One machine, always on** (`auto_stop_machines = "off"`, `min_machines_running = 1`). Hangfire and the outbox run
  in-process, and the cookie encryption keys live on the machine.
- **A `Demo` environment** (`ASPNETCORE_ENVIRONMENT=Demo`):
  - demo users and demo courses seed (`Database:SeedDevelopmentData`), as they do anywhere except Production;
  - the local fake video host is allowed (ADR 0014 allowed it only in Development and Testing). Uploaded videos are
    stored on the machine and are lost on redeploy, which is accepted for a demo. Staging and Production keep the
    strict rule, and a unit test covers all three cases.
- **Migrations run at startup** (`Database:MigrateOnStartup`). Migration bundles arrive with Stage 1b.
- **Secrets only through `fly secrets`**: the database connection string.

## Consequences and known limits (all acceptable for a demo, all fixed by Stage 1b)

- **Redeploys sign everyone out**: the data-protection keys are not persisted (Stage 1b: keys in the database or
  Key Vault).
- **Email through Brevo** (updated 2026-12-10): the email options gained `SmtpUsername` and `SmtpPassword` (both or
  neither, checked on start). Resend was tried first, but without an owned domain it only delivers to the account
  owner. The demo therefore sends through Brevo's SMTP relay (STARTTLS on 587) as a single verified sender address,
  which reaches anyone (free plan: 300 a day). The SMTP key is the Fly secret `Email__SmtpPassword`. Mail from a
  Gmail address sent by Brevo may go to spam; a verified domain (with Brevo or Resend) is needed before real use.
- **Rate limiting by IP sees Fly's proxy**: `ForwardedHeaders` trusts no proxies by default, so all visitors share one
  address for the sign-in limit (20 per minute). Fine for a handful of demo users; production configures the proxy.
- **Not for real learner data**: no backups policy, no POPIA review, demo data and demo passwords are public in the
  README.
