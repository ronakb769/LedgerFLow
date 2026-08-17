# LedgerFlow — Architecture & Decision Record

This document is a running log of architectural decisions. Each entry records the decision,
the alternatives considered, and why the alternative was rejected. Entries are appended,
never rewritten, so the reasoning trail stays intact as the system evolves.

## Status: Phase 1 — Solution Foundation (complete)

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

(Further ADRs recorded here as decisions are made.)
