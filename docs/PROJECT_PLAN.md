# Order Processing Service — Project Decisions

This document records the reasoning behind this project: what it is, why it exists, and the architectural decisions made along the way. It's meant to be readable on its own — by me later, and by anyone (e.g. a recruiter or interviewer) who wants to understand not just what was built, but why.

## Why this project

This project was built as a portfolio piece for a .NET developer job search. Two project ideas were considered:
- **An AI Doc Q&A service** — a chat-with-a-document backend, with real retrieval (chunking + embeddings + vector search), streaming responses, etc.
- **An order-processing service** — a domain with real business rules: order lifecycle, inventory, payments.

**Decision: order-processing service.** The AI idea is broad in the *technologies* it touches but shallow in *business logic* — mostly plumbing to an external API. An order-processing domain instead forces real backend engineering depth: state machines, concurrency control, idempotency, transactional consistency — the concepts that actually come up in .NET system-design interviews, regardless of whether the interviewing company touches AI at all.

## Scope: lean core first

Rather than build every concept at once, the project targets a "lean core" v1 that's interview-ready sooner, with a clear v2 extension path.

**In scope for v1:**
- Order lifecycle modeled as a real state machine (Created → Paid → Shipped → Delivered, plus Cancelled), with guarded transitions — not just a status enum with no rules.
- Concurrency control preventing overselling of stock.
- Idempotent order creation (safe to retry the same request).
- JWT-based auth with roles (Customer / Admin).
- A properly designed read API (pagination, filtering, sorting).
- Automated tests (unit + integration).
- Containerized locally (Docker) and built in CI (GitHub Actions).

**Deliberately deferred to a possible v2:**
- Domain events
- The outbox pattern
- A message broker (RabbitMQ / Azure Service Bus)
- CQRS via MediatR

These are cut not because they don't matter, but because a smaller, fully-finished project demonstrates more discipline than a larger, half-finished one.

## Technology and architecture decisions

| Decision | Choice | Why |
|---|---|---|
| Database | PostgreSQL via EF Core | Free, cross-platform, runs in Docker, widely used outside pure-Microsoft shops |
| .NET version | .NET 10 | Latest LTS as of this writing; .NET 9 is STS and already near end of support, .NET 8 LTS expires within months |
| API style | Controllers (`[ApiController]`, attribute routing) | The more traditional/enterprise pattern — matches what shops running order-processing-like systems in production tend to expect, over the newer Minimal API style |
| Solution structure | Layered: `OrderService.Api`, `OrderService.Domain`, `OrderService.Infrastructure`, `OrderService.Tests` | Demonstrates separation of concerns — a pattern .NET interviews commonly ask about directly |
| Auth | Custom JWT issuance (own register/login endpoints, password hashing, role claims) rather than ASP.NET Core Identity | More transparent — shows understanding of how JWT auth actually works, instead of just wiring up a library. Identity is also heavier and oriented more toward MVC/Razor apps with external logins |

## API design

| Method | Route | Auth | Purpose |
|---|---|---|---|
| POST | `/api/auth/register` | Public | Register a new customer |
| POST | `/api/auth/login` | Public | Authenticate, returns JWT |
| GET | `/api/products` | Public/authenticated | List products available to order against |
| POST | `/api/orders` | Customer | Place a new order (supports `Idempotency-Key` header) |
| GET | `/api/orders` | Customer (own only) / Admin (all) | Paginated/filterable/sortable order list |
| GET | `/api/orders/{id}` | Customer (own) / Admin (any) | Order details |
| PATCH | `/api/orders/{id}/status` | Admin | Transition order status (state-machine guarded) |
| POST | `/api/orders/{id}/cancel` | Customer (own, if cancellable) / Admin | Cancel an order |

## Testing strategy

- **xUnit** with **FluentAssertions** for readable assertions.
- **Unit tests** cover the order state machine (valid and invalid transitions) and business rules in isolation (e.g. cancellation rules, stock checks).
- **Integration tests** use `WebApplicationFactory<Program>` with **Testcontainers.PostgreSql**, so concurrency-token behavior is verified against a real Postgres engine rather than an in-memory substitute.

## Roadmap

1. Domain model + EF Core persistence (entities, migrations, the order state machine)
2. Auth + core Orders/Products API
3. Concurrency control + idempotency
4. Automated test suite
5. Docker, CI, and final README

Each milestone is a valid stopping point — milestone 2 already produces a demoable API end to end.
