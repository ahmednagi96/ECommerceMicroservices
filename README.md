# ECommerce Microservices

An online shop backend built with **ASP.NET Core (.NET 10)** as a set of small services.
A customer fills a basket, checks out, and the order is confirmed or cancelled depending on the stock, even when a service or the message broker is down for a while.

I built it to learn microservices in practice: messaging, sagas, identity, observability, testing, and deployment to a real server.

## Architecture

```mermaid
flowchart LR
    client[Client] --> caddy[Caddy - HTTPS]
    caddy --> gateway[API Gateway - YARP]
    client -. login .-> keycloak[Keycloak]
    gateway --> catalog[Catalog API]
    gateway --> basket[Basket API]
    gateway --> ordering[Ordering API]
    gateway --> bff[Web BFF]
    bff --> ordering
    bff --> catalog
    basket -- gRPC --> catalog
    basket <--> mq[(RabbitMQ)]
    ordering <--> mq
    catalog <--> mq
    catalog --> catalogdb[(Catalog DB)]
    catalog --> redis[(Redis)]
    basket --> basketdb[(Basket DB)]
    ordering --> orderingdb[(Ordering DB)]
```

| Service | Responsibility |
| --- | --- |
| Catalog | Products, prices and stock |
| Basket | The customer's basket and checkout |
| Ordering | Orders, modelled with DDD, and the order saga |
| Web BFF | Joins orders with product details for the "my orders" page |
| API Gateway | Routing, token validation, rate limiting, CORS |

Each service owns its database. No service reads another service's tables.

## What happens at checkout

```mermaid
sequenceDiagram
    participant C as Customer
    participant B as Basket
    participant K as Catalog
    participant O as Ordering
    C->>B: Checkout
    B->>K: Get current prices (gRPC)
    B-->>C: 202 Accepted
    B-)O: BasketCheckedOut (event)
    O->>O: Create Pending order and start the saga
    O-)K: ReserveStock (command)
    alt Stock is available
        K-)O: StockReserved
        O->>O: Order Confirmed
    else Not enough stock
        K-)O: StockReservationFailed
        O->>O: Order Cancelled
    else No reply within 2 minutes
        O->>O: Order Cancelled
    end
```

## Problems this project solves

| Problem | Solution |
| --- | --- |
| The data is saved but the message is lost | Transactional Outbox |
| The same message arrives twice | Inbox, plus idempotent handlers and a unique index on the checkout id |
| One order spans several databases | Saga with compensation (`ReleaseStock`) and a timeout |
| A price changes after the item is in the basket | Price events with a version, and a price check at checkout |
| A cancel and a confirm hit the same order together | Optimistic concurrency with `rowversion` |
| A customer guesses another customer's order id | Ownership check that returns the same 404 as a missing order |

## Tech stack

- **Services:** ASP.NET Core, EF Core, SQL Server, gRPC, YARP
- **Messaging:** RabbitMQ with Wolverine
- **Caching:** HybridCache with Redis
- **Identity:** Keycloak, JWT, roles
- **Observability:** OpenTelemetry, Prometheus, Grafana, Aspire Dashboard, alerts to Discord
- **Testing:** xUnit v3, Testcontainers, message contract tests, `buf` for gRPC contracts
- **Delivery:** GitHub Actions, GHCR, Trivy, Docker Compose, automatic rollback on a failed deploy

## Run it locally

You need Docker with Compose. The full stack uses about 4 GB of memory.

**1. Create the settings files:**

```bash
for f in rabbitmq keycloak grafana; do cp $f.env.example $f.env; done
for s in Catalog Basket Ordering; do cp src/Services/$s/.env.example src/Services/$s/.env; done
```

**2. Edit them:**

| File | What to set |
| --- | --- |
| `src/Services/*/.env` | `DB_NAME` (`CatalogDb`, `BasketDb`, `OrderingDb`), `DB_USER=sa`, a strong `DB_PASSWORD`, and the RabbitMQ user and password |
| `rabbitmq.env` | The same RabbitMQ user and password |
| `keycloak.env` | `POSTGRES_PASSWORD` and `KC_DB_PASSWORD` must be the same value |
| `grafana.env` | Admin user and password, and `GF_SERVER_ROOT_URL=http://localhost:3001` |

**3. Start everything:**

```bash
docker compose up -d --build
docker compose ps
```

| What | Address |
| --- | --- |
| API Gateway | http://localhost:5100 |
| Keycloak | http://localhost:8180 |
| Traces and logs (Aspire Dashboard) | http://localhost:18888 |
| Grafana | http://localhost:3001 |
| RabbitMQ | http://localhost:15672 |

The Keycloak realm and its test users are imported from `keycloak/ecommerce-realm.json`. There is no endpoint to create products yet, so add a few rows to the `Products` table first.

## Run the tests

```bash
dotnet test --project tests/Ordering.Domain.UnitTests/Ordering.Domain.UnitTests.csproj
dotnet test --project tests/Ordering.API.IntegrationTests/Ordering.API.IntegrationTests.csproj
```

The integration tests start a real SQL Server in Docker.

## Delivery

Every pull request runs the gRPC contract check, the build, the tests, and a vulnerability scan of the five images. A merge to `main` deploys to a single Linux server. If a service does not become healthy, the server goes back to the previous version.

Live check: https://shop.ahmed-nagi.pro/health/live

## Known limits

- No frontend and no payment service yet.
- Automated tests cover Ordering only.
- The five images are deployed together, so services are not released independently.
- The gateway keeps rate limit counters in memory, so it runs as a single instance.
- Services connect to SQL Server as `sa`. A real system needs one limited user per service.

For a small team starting a new shop, I would begin with a modular monolith and split out a service only when it needs to scale or be released on its own.

## Design decisions

The reasons behind each choice are written down as ADRs (in Arabic):

- [ADR-003: Messaging library](docs/adr/ADR-003-messaging-library.md)
- [ADR-004: Reliable messaging](docs/adr/ADR-004-reliable-messaging.md)
- [ADR-005: Data across services](docs/adr/ADR-005-data-across-services.md)
- [ADR-006: API Gateway and BFF](docs/adr/ADR-006-api-gateway-and-bff.md)
- [ADR-007: Identity with Keycloak and JWT](docs/adr/ADR-007-identity-keycloak-jwt.md)
- [ADR-008: Saga orchestration](docs/adr/ADR-008-saga-orchestration.md)
- [ADR-009: gRPC between Basket and Catalog](docs/adr/ADR-009-grpc-basket-catalog.md)
- [ADR-010: Observability](docs/adr/ADR-010-observability.md)
- [ADR-011: Testing](docs/adr/ADR-011-testing.md)
- [ADR-012: CI/CD and hosting](docs/adr/ADR-012-cicd-and-hosting.md)

Study notes for each topic are in [docs/notes](docs/notes) (in Arabic).
