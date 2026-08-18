# LedgerFlow

Multi-tenant B2B Invoice & Payment Operations Platform.

Built incrementally, phase by phase, as a learning-oriented production simulation.
See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the running architecture and decision record.

## Solution structure

```
LedgerFlow.slnx
src/
  LedgerFlow.Domain/            # Entities, value objects — zero dependencies
  LedgerFlow.Application/       # Use cases, interfaces, DTOs — depends on Domain only
  LedgerFlow.Infrastructure/    # EF Core, SQL Server, Redis, Hangfire, Blob Storage — depends on Application
  LedgerFlow.Api/               # Controllers, middleware, Swagger — depends on Application + Infrastructure
tests/
  LedgerFlow.UnitTests/
  LedgerFlow.IntegrationTests/
docker/                         # docker-compose.yml (SQL Server); copy .env.example to .env locally
docs/                           # Running architecture/decision record
```

## Local setup

Requires SQL Server reachable locally — either Docker or a local SQL Server/Express instance
(this machine currently uses the latter; see ADR-0006).

```
# Option A: Docker (once available — see ADR-0006 if it isn't yet)
cp docker/.env.example docker/.env   # then set a real SQL_SA_PASSWORD
docker compose -f docker/docker-compose.yml up -d

# Option B: local SQL Server/Express — just point the connection string at it (below)

cd src/LedgerFlow.Api
dotnet user-secrets set "ConnectionStrings:LedgerFlowDb" "<your connection string>"
dotnet user-secrets set "Jwt:SigningKey" "<a random 32+ byte string>"

dotnet build
dotnet test
dotnet run --launch-profile http   # applies migrations + seeds a dev tenant/admin (Development only)
```

Dev login (seeded automatically on first run in Development):
`POST /api/auth/login` with `{"tenantSlug":"acme-demo","email":"admin@acme-demo.test","password":"ChangeMe123!"}`

## Status

Phase 2 — Authentication & Authorization (complete). See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
