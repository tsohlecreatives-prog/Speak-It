# 11. Two-factor sign-in is required for staff

Date: 2026-12-09

## Status

Accepted

## Context

Staff (admins and tutors) can change what every learner sees and, in later stages, see children's work and
messages. A stolen staff password must not be enough to do that. The high-level design says two-factor is
"required for tutors and admins, built in Stage 2". Staff accounts are created by invitation (Stage 2 step 1), and
the first admin comes from a one-off command (`dotnet run -- seed-admin <email>`), never from code or config.

## Decision

- Use ASP.NET Core Identity's built-in **authenticator (TOTP)**: RFC 6238, 6 digits, 30 seconds. No SMS (it can be
  intercepted, costs money per country, and we don't collect phone numbers).
- Set-up shows a **QR code** (rendered in the browser with the `qrcode` package, in the admin chunk only) and the
  text key, then asks for one code to prove the app works. It then shows **10 single-use recovery codes** once.
- **Staff can't do anything until two-factor is on.** A signed-in staff user without a two-factor session can
  reach only the set-up page (route guard on the front end; the server enforces the same rule).
- Sign-in is two steps: password, then `POST /api/v1/auth/sign-in/two-factor` with a code or a recovery code.
  Wrong codes count towards the same **lockout** as wrong passwords (5 failures → 15 minutes).
- Staff endpoints use policies (`AuthPolicies.Admin`, …) that need **both the role and the `amr=mfa` claim** that
  Identity adds after a second-factor sign-in. A staff session from before two-factor was set up can't call them.
- Two-factor is optional for account holders; children never use it (they have PINs, ADR 0007).

## Update 2026-12-10: optional for adults and parents

- Account holders (adults and guardians) may turn on the same authenticator-app sign-in (Google Authenticator or any
  TOTP app) from the account menu → Sign-in security (`/account/security`). The set-up endpoints now allow any
  signed-in staff member or account holder; children get 403.
- `POST /api/v1/auth/two-factor/disable` turns it off. It needs a current code or a recovery code, so a borrowed
  session can't switch it off. It resets the authenticator key and clears the recovery codes, and keeps the current
  session signed in. Staff get 403: for them two-factor stays mandatory.
- Audit actions are now `user.two_factor_enabled`, `user.two_factor_disabled` and `user.recovery_codes_renewed`, with
  the user kind in the details (they were `staff.*`).
- Guardians cannot turn it on for their children. A "two-factor was turned off" email follows once demo email is
  reliable.

## Consequences

- A leaked staff password alone gives no access to staff features.
- Lost phone: a recovery code signs the user in once, and they can then set up a new authenticator. There is no
  admin "reset someone's two-factor" action yet; until there is, a staff member with no phone and no recovery codes
  needs a database-level fix (a known gap, listed in the Stage 2 notes).
- Phone clocks that drift are covered by Identity's small time window.
- The seeded development staff share a fixed key (`DEVSTAFFTWOFACTORKEYDEVSTAFFTWOF`) so local sign-in and the
  end-to-end tests can compute codes. It exists only in Development databases.
- The client must fetch a new antiforgery token after the two-factor step, because tokens are bound to the
  signed-in user (fixed in Stage 2 step 7, found by the end-to-end test).
