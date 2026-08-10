# 0008 — Short-lived access tokens with rotating refresh tokens

**Status:** Accepted

## Context

A JWT is stateless: once issued it is valid until it expires, and there is no way to
revoke it. A single long-lived token is therefore a poor trade-off — long enough to be
convenient means long enough to be dangerous if stolen, and "log out" cannot really
invalidate it. The token already carried a `jti` claim in anticipation of this, but
nothing used it.

## Decision

Issue a **short-lived access token** (JWT, 15 minutes) plus a **long-lived refresh
token** (7 days) that is stored server-side and can be revoked.

- The refresh token is a 256-bit random value, stored only as a SHA-256 hash.
- Every refresh **rotates**: the old token is revoked and a new one issued.
- Presenting an already-rotated token triggers **reuse detection** — every refresh
  token for that user is revoked and the event is audited.
- `logout` revokes the refresh token.

## Consequences

- A stolen access token is useful for at most 15 minutes; revocation and logout act on
  the refresh token, which is the part that lasts.
- Rotation plus reuse detection turns a stolen refresh token into a self-defeating
  weapon: the moment either the thief or the real user refreshes again, the mismatch is
  detected and the whole chain is killed, forcing a fresh login.
- A fast hash (SHA-256) is used, not PBKDF2, because the token is high-entropy — the slow
  hash exists to defend low-entropy passwords, and would only add latency here.
- Refresh tokens accumulate in the table (revoked ones are kept so reuse can be
  detected). A production system would prune expired rows on a schedule; that background
  job is out of scope here.
- State is now kept for refresh tokens, which is the deliberate cost of being able to
  revoke — the access token stays stateless for the hot path.
