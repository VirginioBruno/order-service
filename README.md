# Order Service

A .NET 10 order-processing API that demonstrates guarded order lifecycles, transactional inventory, optimistic concurrency, request idempotency, JWT authentication, and role-based authorization.

Orders follow `Created → Paid → Shipped → Delivered`, with cancellation allowed only from `Created` or `Paid`. These rules live in the domain model rather than controllers. See [docs/PROJECT_PLAN.md](docs/PROJECT_PLAN.md) for the architectural decisions and v1 boundaries.

## Stack and structure

- ASP.NET Core Controllers, custom JWT issuance, and RFC 7807 error responses
- PostgreSQL through EF Core and Npgsql; PostgreSQL `xmin` is the concurrency token
- xUnit and FluentAssertions for unit tests
- `WebApplicationFactory` and Testcontainers.PostgreSql for integration tests
- Docker Compose for local development and GitHub Actions for CI

The solution contains `OrderService.Domain`, `OrderService.Infrastructure`, `OrderService.Api`, and `OrderService.Tests`. Domain has no infrastructure dependency; API composes the other layers.

## Run with Docker Compose

Prerequisites are Docker and Docker Compose. The development defaults below are intentionally local-only.

```bash
docker compose up --build
```

The API is available at `http://localhost:8080`, Swagger UI at `http://localhost:8080/swagger`, and PostgreSQL at `localhost:5432`. Startup applies migrations, creates three deterministic products, and bootstraps `admin@orderservice.local` with password `AdminPassword123!` unless those values are overridden:

```bash
JWT_KEY="a-long-random-development-key" \
BOOTSTRAP_ADMIN_EMAIL="admin@example.com" \
BOOTSTRAP_ADMIN_PASSWORD="a-strong-password" \
docker compose up --build
```

Never use the Compose defaults in a deployed environment. Supply `Jwt__Key`, the connection string, and any bootstrap credentials through the deployment secret store.

## Run from Windows with Docker in WSL

If Docker is installed only inside the `Ubuntu` WSL distribution, use it explicitly:

```powershell
wsl -d Ubuntu -- sh -lc "cd /mnt/e/personalProjects/order-service && docker compose up -d db"
$env:Jwt__Key = "local-development-signing-key-change-me-123456789"
dotnet ef database update --project src/OrderService.Infrastructure --startup-project src/OrderService.Api
dotnet run --project src/OrderService.Api
```

The repository includes a bridge that starts an isolated PostgreSQL database through WSL, runs all Windows .NET tests, and removes only the test containers and volumes afterward:

```powershell
./scripts/test.ps1
```

Use `./scripts/test.ps1 -WslDistro <name> -DatabasePort <port>` if the distro or port differs.

## Run without containers

Set a reachable PostgreSQL connection and a JWT signing key of at least 32 bytes:

```powershell
$env:ConnectionStrings__OrderServiceDb = "Host=localhost;Port=5432;Database=orderservice;Username=orderservice;Password=orderservice"
$env:Jwt__Key = "local-development-signing-key-change-me-123456789"
dotnet ef database update --project src/OrderService.Infrastructure --startup-project src/OrderService.Api
dotnet run --project src/OrderService.Api
```

Swagger UI is served at `/swagger` in Development. Example requests are also available in `src/OrderService.Api/OrderService.Api.http`.

## API

| Method | Route | Authorization | Purpose |
|---|---|---|---|
| POST | `/api/auth/register` | Public | Register a Customer |
| POST | `/api/auth/login` | Public | Return a JWT |
| GET | `/api/products` | Public | List the catalog and current stock |
| POST | `/api/orders` | Customer | Create an order using `Idempotency-Key` |
| GET | `/api/orders` | Customer own / Admin all | Paginated, filtered, sorted list |
| GET | `/api/orders/{id}` | Customer own / Admin any | Get order details |
| PATCH | `/api/orders/{id}/status` | Admin | Move to Paid, Shipped, or Delivered |
| POST | `/api/orders/{id}/cancel` | Customer own / Admin | Cancel and atomically restock |

Order lists accept `page`, `pageSize` (maximum 100), optional `status`, `sortBy=createdAt|totalAmount`, and `sortDirection=asc|desc`.

For order creation, prices are always read from the server-side catalog. The first successful request returns `201 Created`. Repeating the same customer/key/payload returns the existing order with `200 OK`; reusing the key with different items returns `409 Conflict`. Stock and order changes use optimistic concurrency and return a retryable `409` when another request wins the race.

## Tests

```bash
dotnet test
```

When Docker is directly available, integration tests create their own PostgreSQL container through Testcontainers. On Windows with WSL-only Docker, use `scripts/test.ps1`. Unit tests cover the transition matrix, aggregate validation, totals, and stock rules; integration tests cover auth, ownership, roles, idempotency, cancellation/restocking, and concurrent oversell prevention.
