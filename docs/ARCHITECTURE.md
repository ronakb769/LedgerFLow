# LedgerFlow — Architecture & Decision Record

This document is a running log of architectural decisions. Each entry records the decision,
the alternatives considered, and why the alternative was rejected. Entries are appended,
never rewritten, so the reasoning trail stays intact as the system evolves.

## Status: Phase 2 — Authentication & Authorization (complete)

## Decisions

### ADR-0001: Overall architecture style
- **Decision:** Modular monolith using Clean Architecture (Domain / Application / Infrastructure / API layers), not microservices.
- **Why:** Single team, single deployable, no operational need yet for independent scaling/deployment of services. Clean Architecture keeps module boundaries enforceable via project references so a future extraction to services stays possible without a rewrite.

### ADR-0002: Multi-tenancy strategy
- **Decision:** Shared database, single schema, all tenant-scoped tables carry a non-nullable `TenantId` column. Isolation enforced via EF Core global query filters (`HasQueryFilter`) on every entity implementing `ITenantScoped`, seeded from a scoped `ICurrentTenantService` resolved from the JWT `tenant_id` claim per request.
- **Alternatives rejected:** Schema-per-tenant and database-per-tenant give stronger blast-radius isolation and simpler per-tenant backup/restore, but cost far more operationally (migrations run N times, connection pooling complexity, doesn't scale past a modest tenant count) — not justified at LedgerFlow's current scale.
- **Known weakness:** Global query filters only cover EF Core's LINQ pipeline. They do not protect against raw SQL/Dapper, `IgnoreQueryFilters()` misuse, or background jobs (Hangfire) running without request-scoped tenant context.
- **Enforced guardrails (not code-review conventions):**
  1. Raw SQL/Dapper bypass → SQL Server Row-Level Security (RLS) via `SESSION_CONTEXT('TenantId')`, set per connection on open. In scope from day one (Phase 3), accepted as a hard requirement alongside the added setup/perf cost, rather than deferred — this is the actual backstop below the ORM, not just a convention.
  2. `IgnoreQueryFilters()` misuse → isolate cross-tenant access behind a distinct path (separate admin context/handler); an architecture test (NetArchTest) fails the build if `IgnoreQueryFilters()` appears outside that path.
  3. Hangfire jobs → `TenantId` passed as an explicit job parameter, never read from ambient/thread-local state (Hangfire reuses worker threads across jobs). Integration test queues jobs for two tenants back-to-back and asserts no cross-contamination.
  4. New entity missing a filter → architecture test asserts every `ITenantScoped` entity has a registered `HasQueryFilter` in `OnModelCreating`; missing one fails CI.
  5. Write-side: `TenantId` stamped automatically via a `SaveChanges` interceptor, never left to manual assignment.
- **Indexing implication:** `TenantId` is the leading column on composite indexes for tenant-scoped tables.

### ADR-0003: Solution structure, module boundaries, naming conventions
- **Decision:** Single solution, one project per Clean Architecture layer (not per feature) — `LedgerFlow.Domain` (no dependencies), `LedgerFlow.Application` (use cases/interfaces/DTOs, depends on Domain only), `LedgerFlow.Infrastructure` (EF Core, SQL Server, Redis, Hangfire, Blob Storage, external services; depends on Application), `LedgerFlow.Api` (controllers, middleware, DI composition root, Swagger; depends on Application + Infrastructure).
- **Why not per-feature projects:** Premature at this scale/team size — adds project-reference overhead without a real deployment or ownership boundary to justify it. Feature separation is achieved instead via folder structure inside `Application`/`Infrastructure` (`Invoices/`, `Vendors/`, `Approvals/`, `Payments/`, `Tenancy/`, `Identity/`, `Documents/`), organized by feature, not by technical type (no catch-all `Services/`/`Repositories/` folders). Keeps a future service extraction a matter of moving a folder, not untangling one.
- **Repository layout:**
  ```
  LedgerFlow.sln
  src/
    LedgerFlow.Domain/
    LedgerFlow.Application/
    LedgerFlow.Infrastructure/
    LedgerFlow.Api/
  tests/
    LedgerFlow.UnitTests/
    LedgerFlow.IntegrationTests/
  client/
    ledgerflow-web/        # React + TS
  docker/
  docs/
  ```
- **Naming conventions:** Projects: `LedgerFlow.{Layer}`. Use cases: `{Feature}{Action}Command`/`{Feature}{Action}Query` with matching `...Handler` (e.g. `CreateInvoiceCommand` / `CreateInvoiceCommandHandler`). Repositories (`I{Feature}Repository`) used only where genuinely justified — per rule against generic repositories, most reads go through Application-level query handlers querying EF Core directly.

### ADR-0004: Tooling choices made during Phase 1 scaffolding
- **`.slnx` solution format:** .NET 10 SDK's `dotnet new sln` now defaults to the XML-based `.slnx` format over the legacy `.sln`. Kept as generated — supported by current VS/VS Code/CLI, simpler diffs than classic `.sln`.
- **Swashbuckle.AspNetCore over built-in `Microsoft.AspNetCore.OpenApi`:** The .NET 10 Web API template defaults to the built-in OpenApi package, which emits an OpenAPI document but ships no Swagger UI out of the box. Swapped for Swashbuckle to get the classic `/swagger` UI, since the spec calls for Swagger specifically and it's the tool interviewers expect to see used.
- **`TreatWarningsAsErrors=true`** in `Directory.Build.props`: catches nullable-reference and analyzer issues at build time rather than letting them accumulate. Trade-off acknowledged: slightly slows early prototyping when experimenting with new APIs; revisit if it becomes friction rather than signal.
- **Test stack:** xUnit + FluentAssertions + NSubstitute (unit), + `Microsoft.AspNetCore.Mvc.Testing` (integration, in-memory `TestServer`). Integration tests will move to a real Dockerized SQL Server via Testcontainers once EF Core is introduced (Phase 2) — `WebApplicationFactory` alone isn't sufficient once persistence and tenant isolation need verifying.

### ADR-0005: Authentication & Authorization design
- **Use case pattern:** Plain injected handler classes (`{Feature}{Action}Command` + matching `...CommandHandler`, registered in DI), not MediatR. Rejected MediatR for now — no cross-cutting pipeline behavior (validation/logging/transactions) complex enough yet to justify the indirection; revisit if that changes.
- **`IApplicationDbContext` in `Application`:** `Application` references `Microsoft.EntityFrameworkCore` (for `DbSet<T>`) to expose an `IApplicationDbContext` interface (`DbSet<User> Users`, etc.), implemented by `Infrastructure`'s `LedgerFlowDbContext`. Technically a controlled exception to "Application has zero framework dependencies" — accepted because `DbSet<T>`/`IQueryable` is treated as a query abstraction, not a concrete provider; the concrete SQL Server/Npgsql provider package stays confined to `Infrastructure`. No generic repository wrapper — handlers query `DbSet<T>` directly via LINQ, per ADR-0003's naming conventions.
- **Tenant timing:** `TenantId` added to `User` and JWT claims now, backed by a minimal `Tenant` stub entity (`Id`, `Name`). Full isolation enforcement (query filters, RLS) still lands in Phase 3 — schema and claim shape won't need to change underneath it.
- **User uniqueness:** `(TenantId, NormalizedEmail)` composite unique index, not globally unique email — the same person may legitimately hold accounts across two tenant organizations in a B2B platform.
- **No public self-registration:** users are provisioned by a tenant admin (deferred to a later phase); Phase 2 seeds one dev tenant + admin user and covers Login/Refresh/Logout only.
- **Refresh token rotation:** one-time-use tokens, rotated on every refresh; the previous token's row is marked used (`ReplacedByTokenId` links the chain). Presenting an already-rotated token revokes the entire token family, forcing re-login. Tokens stored as a SHA-256 hash, never raw value — mirrors password-storage reasoning, protects sessions if the DB is exfiltrated.
- **Token transport:** access token returned in the response body (SPA holds it in memory only, never localStorage); refresh token set as an httpOnly, secure, `SameSite=Strict` cookie — inaccessible to JS, meaningfully reduces XSS-based token theft. Requires CORS `credentials: include` on the React side.
- **JWT signing:** HMAC-SHA256 (symmetric), signing key via user-secrets locally / Key Vault in prod. Accepted trade-off: if a service is ever extracted from the monolith, it would need the same signing secret to validate tokens — RS256 (asymmetric) would avoid that but isn't justified while only one API validates its own tokens.
- **Password hashing:** `PasswordHasher<TUser>` from `Microsoft.Extensions.Identity.Core` used standalone as the `IPasswordHasher` implementation (PBKDF2-HMAC-SHA256, adaptive iterations) — not the full ASP.NET Core Identity framework (`UserManager`, its own `DbContext` assumptions), which would conflict with the existing entity model.
- **Primary keys:** `Guid` via `Guid.CreateVersion7()` (time-ordered/sequential GUIDs, .NET 9+) rather than sequential `int` identity or random `Guid.NewGuid()` (v4) — avoids clustered-index fragmentation from random GUIDs while keeping IDs non-enumerable and globally unique without a DB round-trip.
- **Timing-attack mitigation:** login always executes password verification, even for a non-existent email (against a dummy hash), so response time doesn't leak account existence.

### ADR-0006: Local development database — SQLEXPRESS instead of Docker (temporary)
- **Situation:** Docker Desktop's daemon fails to start on this machine — its Linux engine (`desktop-linux` context) requires WSL2, which isn't installed. Installing it (`wsl --install`) needs admin elevation and a reboot.
- **Decision:** Rather than block on that, local development connects directly to the machine's existing SQL Server Express instance (`.\SQLEXPRESS`, Windows/Trusted authentication) via the `ConnectionStrings:LedgerFlowDb` user-secret. `docker/docker-compose.yml` is unchanged and remains the intended path once WSL2 is set up — this is a local workaround, not a reversal of the containerized-dev-environment goal.
- **Verified:** `dotnet ef database update` applied the `InitialAuth` migration successfully against `.\SQLEXPRESS`, creating `Tenants`, `Users`, `RefreshTokens` with the indexes and FK cascade as designed.
- **Follow-up:** Revisit Docker (`wsl --install` + reboot) when convenient; not blocking further phases.

### ADR-0007: Refresh token rotation made concurrency-safe; grace window for legitimate races
- **Problem found:** the original rotation logic (read token → check `RevokedAt == null` → call `Revoke()` → `SaveChangesAsync`) had a read-then-write race. Two concurrent requests presenting the *same* refresh token (realistic: multiple browser tabs sharing cookies, both idle-timing-out and refreshing near-simultaneously) could both read `RevokedAt == null` before either had committed, both believe they'd "won," and — worse — the naive fix of "any revoked-token presentation is reuse" would treat the *losing* tab's request as an attack and revoke the user's entire session family, logging out a legitimate concurrent user.
- **Decision — atomicity:** the predecessor token is claimed via a single atomic conditional `ExecuteUpdateAsync` (`UPDATE ... WHERE Id = @id AND RevokedAt IS NULL`, single SQL statement, race-safe under default READ COMMITTED via SQL Server's row lock) executed *before* the new token is persisted — so a losing request never leaves an orphaned, never-issued token row behind. Only the request whose UPDATE actually affects a row "wins."
- **Decision — grace window, not blanket reuse-punishment:** when a request presents a token that's already revoked, the benign/attack determination (`RefreshTokenRotationPolicy.IsBenignConcurrentRotation`) is driven purely by **durable DB state** — `ReplacedByTokenId` is non-null (revoked *by a rotation*, not a security wipe, which leaves it null) and `RevokedAt` falls within a bounded grace window (10s). This is independent of any cache, so it holds even across process restarts or multiple instances. Only revocation outside the window, or with no successor at all, is treated as genuine reuse and revokes the full active-token family for that user (unchanged from ADR-0005).
- **Decision — recovering the successor for the losing request:** raw refresh tokens are never persisted (only their hash), so a losing request can't be handed the literal bytes of the winner's new token from the database alone. A short-TTL, per-instance `IRotationGraceCache` (in-memory, `IMemoryCache`) caches the winner's raw successor keyed by the predecessor's hash, checked only *after* the DB-driven benign/attack decision — it is never the security boundary, only a convenience. On a cache miss within an otherwise-benign grace window (instance restart, eviction, or — before Phase 10 adds Redis — a second app instance without a shared cache), the handler mints a fresh **sibling** token for the same user rather than failing the legitimate request or, worse, punishing it as an attack. Noted as a temporary gap to close when Redis lands.
- **Bug found and fixed during live verification, not caught by unit tests:** `ExecuteUpdateAsync` writes directly to the database and bypasses EF Core's change tracker. A losing request that re-queried the predecessor token by `Id` got back the *stale, already-tracked* in-memory instance via EF Core's identity resolution — still showing `RevokedAt == null` — rather than the fresh post-update row, causing every concurrent race to be misdiagnosed as genuine reuse and the whole family revoked regardless of the fix above. Root-caused via direct DB inspection (`sqlcmd`) after a live two-tab race test showed the "winning" token revoked 62ms after creation with no replacement — the family-revocation signature. Fixed with `.AsNoTracking()` on every read-only lookup in this handler. Kept as a standing lesson: mixing `ExecuteUpdateAsync`/`ExecuteDeleteAsync` with tracked entities in the same `DbContext` instance is a correctness hazard, not just a performance nuance — verify such paths against a real database, not just mocks.
- **Client-side coordination (e.g. a single in-flight refresh promise shared across tabs/requests) is deliberately deferred** — an optimization to reduce how often the race happens at all, not a substitute for the server being correct when it does.
- **`FamilyId` (per-login-chain revocation scope) deliberately deferred.** Family revocation today scopes to "all active tokens for this `UserId`" — genuine reuse detection on one session logs the user out of every session, including unrelated ones on other devices. A per-chain `FamilyId` would scope revocation more precisely, but is a real schema/behavior change, not a bug fix; revisit as a separate, deliberate decision.

**Follow-up fixes made after a design review of this ADR, before it was considered complete:**
- **Transactional atomicity.** The initial version claimed the predecessor via `ExecuteUpdateAsync` and only *then* inserted the successor, unguarded. If the insert failed after the claim had already committed, the predecessor would be left permanently revoked with `ReplacedByTokenId` pointing at a token that was never actually persisted — a dangling reference breaking that session with no recovery path. Fixed by wrapping the claim and the insert in one `IDbContextTransaction`, committed only after both succeed.
- **Bounded cache retry before the sibling-mint fallback.** A losing request now polls `IRotationGraceCache` up to twice (50ms apart) before falling back to minting a sibling token — real races resolve in milliseconds, so this lets almost all of them share the winner's actual successor via the cache instead of needing the fallback at all. The cache is populated *before* the winning transaction commits (not after), since the row lock held during that transaction is what blocks the loser — by the time COMMIT releases it and unblocks them, the cache is already warm.
- **Automated integration tests added** (`RefreshTokenConcurrencyTests`, against the real local SQL Server, not mocked): concurrent same-token refresh resolving cleanly, genuine replay outside the grace window revoking the family, and — using two independent `WebApplicationFactory` instances, each with its own DI container and therefore its own cache — a deterministic reproduction of the "second app instance without a shared cache" scenario, proving the sibling-mint fallback engages correctly rather than misfiring as reuse.

(Further ADRs recorded here as decisions are made.)
