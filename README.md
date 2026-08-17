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

```
cp docker/.env.example docker/.env   # then set a real SQL_SA_PASSWORD
docker compose -f docker/docker-compose.yml up -d
dotnet build
dotnet test
```

## Status

Phase 1 — Solution Foundation (complete). See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
