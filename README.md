# Order Service

A backend service for managing product orders — customers place orders against a product catalog, stock is tracked and never oversold, and orders move through a guarded lifecycle (Created → Paid → Shipped → Delivered, or Cancelled) enforced by the domain model rather than left to the caller.

For the reasoning behind the technology and architecture choices below, see [docs/PROJECT_PLAN.md](docs/PROJECT_PLAN.md).

## Tech stack

- **.NET 10** / ASP.NET Core Web API (Controllers)
- **PostgreSQL** via EF Core (`Npgsql.EntityFrameworkCore.PostgreSQL`)
- **JWT** authentication with role-based authorization (Customer / Admin)
- **xUnit** + **FluentAssertions** for unit tests, **Testcontainers.PostgreSql** + `WebApplicationFactory` for integration tests
- **Docker** / docker-compose for local running, **GitHub Actions** for CI

## Project structure

```
order-service/
├── src/
│   ├── OrderService.Api/             # Controllers, auth, HTTP concerns
│   ├── OrderService.Domain/          # Entities, the order state machine, business rules
│   └── OrderService.Infrastructure/  # EF Core DbContext, migrations, persistence
├── tests/
│   └── OrderService.Tests/           # Unit + integration tests
└── docs/
    └── PROJECT_PLAN.md               # Decisions and rationale
```

## Getting started

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download), Docker (for PostgreSQL).

```bash
# start Postgres
docker compose up -d db

# apply EF Core migrations
dotnet ef database update --project src/OrderService.Infrastructure --startup-project src/OrderService.Api

# run the API
dotnet run --project src/OrderService.Api
```

The API exposes Swagger UI at `/swagger` when running in development.

## API overview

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

## Testing

```bash
dotnet test
```

Unit tests cover the order state machine and business rules in isolation; integration tests spin up a real PostgreSQL container via Testcontainers to exercise the API and concurrency behavior end to end.

## Status

This project is under active development. See [docs/PROJECT_PLAN.md](docs/PROJECT_PLAN.md) for the current roadmap and what's in/out of scope for this version.
