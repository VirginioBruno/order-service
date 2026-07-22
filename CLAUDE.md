# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project state

The v1 service is implemented. It includes the domain model and state machine, EF Core/PostgreSQL persistence,
custom JWT authentication, Products and Orders controllers, idempotent order creation, optimistic concurrency,
unit and PostgreSQL integration tests, Docker Compose, and GitHub Actions. Continue to check the implementation
before changing behavior; `docs/PROJECT_PLAN.md` records the intended design and v1 boundaries.

Read `docs/PROJECT_PLAN.md` before making architectural decisions — it records the reasoning behind technology and
scope choices (e.g. why Controllers over Minimal APIs, why custom JWT over ASP.NET Core Identity, what's
deliberately deferred to v2) so those decisions aren't relitigated.

## What this service is

A backend order-processing API: customers place orders against a product catalog, stock is tracked and never
oversold, and orders move through a guarded lifecycle enforced by the domain model:

```
Created → Paid → Shipped → Delivered
   └────────→ Cancelled
```

Target API surface (see README.md for the full table):

| Method | Route | Auth | Purpose |
|---|---|---|---|
| POST | `/api/auth/register` | Public | Register a new customer |
| POST | `/api/auth/login` | Public | Authenticate, returns JWT |
| GET | `/api/products` | Public/authenticated | List products available to order against |
| POST | `/api/orders` | Customer | Place a new order (supports `Idempotency-Key` header) |
| GET | `/api/orders` | Customer (own) / Admin (all) | Paginated/filterable/sortable order list |
| GET | `/api/orders/{id}` | Customer (own) / Admin (any) | Order details |
| PATCH | `/api/orders/{id}/status` | Admin | Transition order status (state-machine guarded) |
| POST | `/api/orders/{id}/cancel` | Customer (own, if cancellable) / Admin | Cancel an order |

## Architecture

Layered solution, three `src/` projects plus one test project, wired as:

```
OrderService.Api  ──▶  OrderService.Domain
       │                      ▲
       └──▶  OrderService.Infrastructure ──▶ (Domain)
```

- **`OrderService.Domain`** — entities, the order state machine, and business rules (stock checks, cancellation
  rules). No dependencies on the other projects. This is where lifecycle transition guards belong, not in
  controllers or services.
- **`OrderService.Infrastructure`** — EF Core `DbContext`, migrations, persistence. Depends only on `Domain`.
- **`OrderService.Api`** — Controllers (`[ApiController]` + attribute routing, not Minimal APIs), JWT
  auth/authorization, HTTP concerns. References both `Domain` and `Infrastructure`.
- **`OrderService.Tests`** — references all three `src` projects. Intended split per `docs/PROJECT_PLAN.md`: xUnit
  + FluentAssertions unit tests for the state machine and business rules in isolation, and integration tests using
  `WebApplicationFactory<Program>` + `Testcontainers.PostgreSql` against a real Postgres engine (needed to verify
  concurrency-token/optimistic-concurrency behavior, which an in-memory provider can't exercise faithfully).

Key design decisions to preserve when implementing:
- Auth is **custom-built** (own register/login endpoints, password hashing, role claims), not ASP.NET Core
  Identity — intentional, to demonstrate understanding of JWT mechanics rather than wrapping a library.
- Order creation must be **idempotent** via the `Idempotency-Key` header — safe to retry.
- Stock/oversell prevention relies on **concurrency control** (optimistic concurrency tokens), verified against
  real Postgres in integration tests, not mocked.
- Explicitly **out of scope for v1** (don't add unless asked): domain events, the outbox pattern, a message broker
  (RabbitMQ/Azure Service Bus), CQRS/MediatR.

## Commands

```bash
# build
dotnet build

# run the API (Swagger UI at /swagger in Development)
dotnet run --project src/OrderService.Api

# run all tests
dotnet test

# run a single test project
dotnet test tests/OrderService.Tests/OrderService.Tests.csproj

# run a single test by name filter
dotnet test --filter "FullyQualifiedName~TestClassName.TestMethodName"

# EF Core migrations (once a DbContext exists)
dotnet ef migrations add <Name> --project src/OrderService.Infrastructure --startup-project src/OrderService.Api
dotnet ef database update --project src/OrderService.Infrastructure --startup-project src/OrderService.Api
```

On this Windows workstation Docker runs inside the `Ubuntu` WSL distribution. Use `scripts/test.ps1` for the full
suite or prefix Compose commands with `wsl -d Ubuntu --`; see the README for exact commands.

Package source is pinned to nuget.org only via `NuGet.Config` (`<clear />` then `nuget.org`).
