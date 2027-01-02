[![Enterprise Order Fulfillment CI Pipeline](https://github.com/srsadek/Enterprise-Order-Fulfillment/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/srsadek/Enterprise-Order-Fulfillment/actions/workflows/ci.yml)

# Enterprise Order Fulfillment — Event-Driven .NET & GCP Quality Engineering Showcase

A self-contained, event-driven `.NET 11` microservices system demonstrating **distributed order fulfillment choreography**, **transactional data consistency**, and **reproducible local cloud emulation** using **Google Cloud Pub/Sub** and **Cloud Spanner**—designed to run 100% locally via Docker Compose with zero cloud credentials.

---

## Why This Project Exists (SDET & Quality Engineering Focus)

Modern backend systems are asynchronous, eventual-consistency pipelines where traditional UI or single-service unit tests miss the hardest production bugs: duplicate message delivery, poison payloads, partial inventory commits, and cross-service trace loss.

This repository is built as an **SDET & Distributed Systems Engineering showcase** to demonstrate how to architect, containerize, and validate event-driven microservices end-to-end:

- **Asynchronous Event Choreography:** Multi-service pub/sub workflow across `OrderIngest.Api`, `OrderProcessor.Worker`, and `InventoryReservation.Worker` over GCP Pub/Sub.
- **Strong Transactional Consistency & Relational Interleaving:** Cloud Spanner interleaved parent-child schema (`Orders` → `OrderItems` with `ON DELETE CASCADE`) and atomic read-write transactions for inventory deduction and audit logging.
- **Failure-Mode & Reliability Patterns:**
  - **Transactional outbox and idempotency.** The order processor commits the order, its items and the pending confirmation together before acknowledging the submission. The relay retries pending confirmations. Inventory checks the order ID inside the stock transaction so a replay cannot deduct stock twice.
  - **Dead-Letter Queue (DLQ) Isolation:** Malformed JSON or invalid order payloads are routed to `orders-dlq` (`OrderRejectedEvent`) so poison messages never block the processing pipeline.
  - **All-or-Nothing Inventory Contention Handling:** Multi-item orders check all SKUs/regions atomically—either reserving every item (`INVENTORY_RESERVED`) or recording `FAILED_INSUFFICIENT_STOCK` and marking the order `BACKORDERED`.
  - **End-to-End Traceability:** `X-Correlation-ID` propagates from HTTP ingestion through Pub/Sub message attributes into Spanner `Orders` and `InventoryReservations` records.
- **Zero-Cloud, Deterministic Environment Provisioning:** `EmulatorProvisioner` automatically bootstraps Pub/Sub topics/subscriptions, Cloud Spanner instance/database/DDL, and deterministic seed stock on startup—enabling one-command local verification and CI readiness.
- **Security-Conscious Containerization:** Multi-stage `.NET 11` Dockerfiles running under non-root UIDs (`USER $APP_UID` / `USER app`), aligned with strict container security policies (e.g., OpenShift non-root constraints).

---

## Architecture & Event Flow

```mermaid
flowchart LR
    Client([Client / HTTP]) -->|POST /api/orders| API[OrderIngest.Api<br/>:5000 -> :8080]
    API -->|OrderSubmittedEvent| T1[(Pub/Sub:<br/>orders-submitted)]
    T1 -->|orders-submitted-processor-sub| OP[OrderProcessor.Worker]
    OP -->|Atomic Tx: Orders + OrderItems<br/>+ OutboxMessages PENDING| DB[(Cloud Spanner<br/>orders-spanner-db)]
    OP -->|Invalid / Malformed| DLQ[(Pub/Sub:<br/>orders-dlq)]
    OP -.->|OutboxRelayWorker polls PENDING<br/>& publishes OrderConfirmedEvent| T2[(Pub/Sub:<br/>orders-confirmed)]
    T2 -->|orders-confirmed-inventory-sub| IR[InventoryReservation.Worker]
    API -->|POST /api/orders/id/cancel<br/>OrderCancelledEvent| T3[(Pub/Sub:<br/>orders-cancelled)]
    T3 -->|orders-cancelled-inventory-sub| IR
    IR -->|Atomic Reserve / Backorder / Release<br/>INVENTORY_RESERVED / BACKORDERED / CANCELLED| DB
```

### Order Lifecycle States
1. **`ACCEPTED`** — `OrderIngest.Api` validates the request, assigns `OrderId` (`ORD-...`) and `CorrelationId`, computes an 8% tax + totals, publishes `OrderSubmittedEvent`, and returns `202 Accepted`.
2. **`ORDER_CREATED`** — `OrderProcessor.Worker` persists `Orders`, interleaved `OrderItems`, and a `PENDING` `OutboxMessages` row inside one atomic Spanner transaction (or routes invalid/malformed payloads to `orders-dlq` as `OrderRejectedEvent`). `OutboxRelayWorker` reliably publishes `OrderConfirmedEvent` from `OutboxMessages` and marks it `PUBLISHED`.
3. **`INVENTORY_RESERVED`** or **`BACKORDERED`** — `InventoryReservation.Worker` checks `InventoryStock` for every line item in an all-or-nothing Spanner transaction:
   - Sufficient stock across all items: decrements `AvailableQuantity`, increments `ReservedQuantity`, writes `RESERVED` rows to `InventoryReservations`, and updates `Orders.Status` to `INVENTORY_RESERVED`.
   - Any missing SKU/region or shortfall: writes a `FAILED_INSUFFICIENT_STOCK` audit row to `InventoryReservations` and updates `Orders.Status` to `BACKORDERED`.
4. **`CANCELLED`** — `POST /api/orders/{orderId}/cancel` publishes `OrderCancelledEvent` to `orders-cancelled`. `InventoryReservation.Worker` atomically releases reserved stock back to `InventoryStock.AvailableQuantity`, marks `InventoryReservations.Status` as `RELEASED`, and updates `Orders.Status` to `CANCELLED`.

---

## What I found while testing order retries

I found two failure windows while tracing what happens when an order is retried.

1. **The order commits but publication fails.** Skipping the duplicate submission would leave the order without a confirmation. Saving the pending event in the order transaction gives the relay a record to retry independently.
2. **Pub/Sub accepts the confirmation but the relay crashes before recording success.** The next attempt can publish the same confirmation again. The inventory worker checks existing reservations by order ID before changing stock. This check still works after the outbox row expires.

### Outbox retries and recovery

The relay checks for due messages once a second. A new row starts as `PENDING` with no scheduled time. After a failure the relay saves the next attempt time in Spanner. The four waits are 5, 15, 30 and 60 seconds. Other orders can proceed while a message waits.

After five recorded failures the relay logs an error and marks the row `FAILED`. This is the dead-letter store for outgoing confirmations. The separate Pub/Sub dead-letter topic handles invalid incoming orders. Only successfully published rows get a publication timestamp and become eligible for cleanup seven days later.

Before replaying a failed event, inspect its `LastError`, order and reservation. A publish can succeed even if recording success fails. Correct the cause, then an authorized operator can reset one reviewed row using its bound ID. The next poll retries the same payload. This operation belongs to application support and is never run by the specs.

```sql
UPDATE OutboxMessages
SET Status = 'PENDING', RetryCount = 0, NextAttemptAtUtc = NULL
WHERE OutboxId = @outboxId AND Status = 'FAILED' AND PublishedAtUtc IS NULL
```

For an existing database, apply the schema change before starting the updated worker. The emulator provisioner adds the column when run against an existing outbox. For managed Spanner, apply `ALTER TABLE OutboxMessages ADD COLUMN NextAttemptAtUtc TIMESTAMP` once if the column is missing.

---

## Solution Components

Solution file: [`EnterpriseOrderFulfillment.slnx`](EnterpriseOrderFulfillment.slnx)

| Component | Type | Responsibility |
| :--- | :--- | :--- |
| **`src/Shared.Contracts`** | Class Library | Shared request DTOs (`CreateOrderRequest`, `AddressDto`, `OrderItemRequestDto`), event contracts (`OrderSubmittedEvent`, `OrderConfirmedEvent`, `OrderRejectedEvent`), and GCP resource constants (`GcpTopology`). |
| **`src/Shared.Data`** | Class Library | Cloud Spanner execution wrapper (`ISpannerDbExecutor`, `SpannerDbExecutor`) and DI registration (`AddSpannerExecutor`) configured for `EmulatorDetection.EmulatorOnly`. |
| **`src/EmulatorProvisioner`** | Console App (one-shot) | Provisions Pub/Sub topics/subscriptions (`PubSubProvisioner`), creates the Spanner instance, database, and DDL tables (`SpannerSchemaProvisioner`), and seeds initial `InventoryStock` rows (`InventorySeeder`). |
| **`src/OrderIngest.Api`** | ASP.NET Core Minimal API | Exposes `GET /health`, `POST /api/orders` (with `Idempotency-Key` deduplication), `GET /api/orders/{orderId}`, and `POST /api/orders/{orderId}/cancel`. Publishes `OrderSubmittedEvent` / `OrderCancelledEvent` and queries Spanner. |
| **`src/OrderProcessor.Worker`** | .NET Worker Service | Runs two hosted services: `OrderSubscriptionWorker` (consumes `orders-submitted-processor-sub`, atomically persists `Orders` + `OrderItems` + `OutboxMessages`, routes invalid payloads to `orders-dlq`) and `OutboxRelayWorker` (relays `PENDING` outbox events to `orders-confirmed`). |
| **`src/InventoryReservation.Worker`** | .NET Worker Service | Runs two hosted services: `InventorySubscriptionWorker` (consumes `orders-confirmed-inventory-sub` for all-or-nothing reservation) and `InventoryCancellationWorker` (consumes `orders-cancelled-inventory-sub` to release reserved stock). |
| **`tests/OrderFulfillment.UnitTests`** | xUnit Test Project | Fast unit test suite covering order validation, tax/total enrichment calculations, and GCP topology configuration. |
| **`tests/OrderFulfillment.Specs`** | Reqnroll BDD E2E Suite | 13 cases covering order validation, inventory, concurrent orders, duplicate events, dead letters and correlation IDs. |

---

## GCP Emulator Topology

Configured in `GcpTopology` with default project ID `local-enterprise-project`:

- **Pub/Sub Emulator (`:8085`)**
  - `orders-submitted` → `orders-submitted-processor-sub`
  - `orders-confirmed` → `orders-confirmed-inventory-sub`
  - `orders-cancelled` → `orders-cancelled-inventory-sub`
  - `orders-dlq` → `orders-dlq-audit-sub`
- **Cloud Spanner Emulator (`:9010` gRPC, `:9020` REST)**
  - Instance: `fulfillment-instance` | Database: `orders-spanner-db`
  - Tables: `Orders`, `OrderItems` (`INTERLEAVE IN PARENT Orders ON DELETE CASCADE`), `InventoryStock`, `InventoryReservations`, `OutboxMessages`, `ApiIdempotencyKeys`
- **Seeded `InventoryStock` SKUs** (from `InventorySeeder`):
  - `SKU-FLASH-001` (`US-EAST`) — `50` available
  - `SKU-FLASH-002` (`US-WEST`) — `25` available
  - `SKU-FLASH-003` (`US-CENTRAL`) — `100` available

---

## Prerequisites

- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (with Docker Compose v2) — **only requirement for containerized execution**
- [.NET 11 SDK](https://dotnet.microsoft.com/) for building the solution on the host
- .NET 8 runtime and a compatible SDK for running the Reqnroll specs on the host

---

## Quickstart (Docker Compose — Recommended)

1. **Clone the repository and navigate to the solution root:**
   ```bash
   git clone https://github.com/srsadek/Enterprise-Order-Fulfillment.git
   cd enterprise-order-fulfillment
   ```

2. **Start emulators, provisioner, API, and workers:**
   ```bash
   docker compose up --build
   ```
   Wait until `emulator-provisioner` exits cleanly (`Provisioning complete!`) and `order-ingest-api`, `order-processor-worker`, and `inventory-reservation-worker` are listening.

3. **Verify the API health endpoint:**
   ```bash
   curl http://localhost:5000/health
   ```

4. **Submit a sample order (Happy Path -> `INVENTORY_RESERVED`):**
   ```bash
   curl -i -X POST http://localhost:5000/api/orders \
     -H "Content-Type: application/json" \
     -H "X-Correlation-ID: demo-happy-001" \
     -d '{
       "customerId": "CUST-9001",
       "customerEmail": "procurement@enterprise.io",
       "customerTier": "ENTERPRISE",
       "paymentMethod": "WIRE_TRANSFER",
       "currency": "USD",
       "address": {
         "street": "100 Cloud Way",
         "city": "New York",
         "state": "NY",
         "postalCode": "10001",
         "country": "USA"
       },
       "items": [
         {
           "sku": "SKU-FLASH-001",
           "productName": "Limited Edition Mechanical Keyboard",
           "quantity": 2,
           "unitPrice": 150.00,
           "preferredWarehouseRegion": "US-EAST"
         }
       ]
     }'
   ```
   You should receive `202 Accepted` with an `orderId` (e.g., `ORD-...`) and see logs across `order-ingest-api`, `order-processor-worker`, and `inventory-reservation-worker` confirming persistence and inventory reservation.

5. **Query the persisted order & inventory reservation status:**
   ```bash
   curl http://localhost:5000/api/orders/<orderId>
   ```
   You can also run the preconfigured requests directly in [`src/OrderIngest.Api/smoke-tests.http`](src/OrderIngest.Api/smoke-tests.http).

6. **Test a backorder path (`BACKORDERED`):**
   Request more than the seeded quantity (e.g., `"quantity": 999` for `SKU-FLASH-001` in `US-EAST`) and query `GET /api/orders/<orderId>` to inspect `status: "BACKORDERED"` and the `FAILED_INSUFFICIENT_STOCK` reservation record.

7. **Stop and clean up containers:**
   ```bash
   docker compose down
   ```

---

## Running Locally from IDE / .NET CLI (Optional)

If you want to debug the `.NET` services directly on your host while running the emulators in Docker:

1. **Start only the emulators:**
   ```bash
   docker compose up -d pubsub-emulator spanner-emulator
   ```

2. **Provision Pub/Sub, Spanner schema, and seed inventory:**
   ```bash
   dotnet run --project src/EmulatorProvisioner/EmulatorProvisioner.csproj
   ```

3. **Start the API and both workers** (in separate terminals, or via Visual Studio using the multi-project profile in `EnterpriseOrderFulfillment.slnLaunch.user`):
   ```bash
   dotnet run --project src/OrderIngest.Api/OrderIngest.Api.csproj
   dotnet run --project src/OrderProcessor.Worker/OrderProcessor.Worker.csproj
   dotnet run --project src/InventoryReservation.Worker/InventoryReservation.Worker.csproj
   ```
   Each project's `Properties/launchSettings.json` sets `GCP_PROJECT_ID=local-enterprise-project`, `PUBSUB_EMULATOR_HOST=localhost:8085`, and `SPANNER_EMULATOR_HOST=localhost:9010`.

---

## Running Tests

### Unit Tests (No Docker Required)

```bash
dotnet test EnterpriseOrderFulfillment.slnx --filter "Category!=e2e"
```

### Run Reqnroll scenarios locally

Run from the repository root with the .NET 8 runtime and a compatible SDK. The test runner connects to services you start separately. If the services already run in Docker with ports 5000 (API), 8085 (Pub/Sub) and 9010 (Spanner) published, you can run the tests directly from your IDE or terminal.

Once [the API health check](http://localhost:5000/health) returns HTTP 200, run the valid order scenario or the full suite.

```powershell
$env:TEST_ENVIRONMENT = "Local"
dotnet test tests/OrderFulfillment.Specs --filter "Category=validOrder"
dotnet test tests/OrderFulfillment.Specs --filter "Category=e2e"
```

To run another scenario, select it in Visual Studio Test Explorer or use `--list-tests` and filter by `DisplayName~substring`. Use `Category=orders`, `Category=inventory` or `Category=messaging` to run a group. Avoid simultaneous runs against shared inventory because orders change stock levels.

### Run the full suite in Docker

One Compose run starts the dependencies and runs all 13 scenarios in a single test container. The provisioner exits after setup. The emulators, API and workers stay available until cleanup. GitHub Actions uses the test runner exit code and always runs the cleanup step. To reproduce the run locally, use the first command and then clean up with the second.

```bash
docker compose --profile test run --build --rm -T test-runner
docker compose --profile test down -v
```

### Allure reports

![Local Allure run showing 13 passing scenarios across six feature groups](docs/allure-overview.png)

To run the suite without a commit, open [Actions](https://github.com/srsadek/Enterprise-Order-Fulfillment/actions/workflows/ci.yml), choose **Run workflow**, select **main** and confirm. Wait for the run to finish before starting another comparison.

Open the GitHub Actions run summary and download `Allure-E2E.html`. Open it in a browser to inspect scenario steps and attachments. A failed test still produces a report if Reqnroll wrote results. The workflow requests 30 days of artifact retention.

For a local Debug run from Visual Studio Test Explorer, use Allure 3 from the repository root.

```powershell
$output = "tests/OrderFulfillment.Specs/bin/Debug/net8.0"
allure awesome "$output/allure-results" --single-file --output "$output/allure-standalone"
```

Open `index.html` in the output folder. Move old results aside before a new test run to avoid grouping earlier executions as retries. Use synthetic data for local and CI runs. Review attachments and exception traces before sharing a report.

#### Comparing runs

Manual runs on `main` share history with pushes to `main`. Each pull request and manually selected branch has separate history. The first run establishes a baseline. Later runs restore the latest available history artifact, drop entries older than 30 days and append the current results, including failures. The HTML report includes Allure trends. The Actions summary shows each scenario's final outcome counts, with retries counted once per run.

The workflow saves `history.jsonl` in the `allure-history-local-main`, `allure-history-local-<PR number>` or `allure-history-local-manual` artifact. Keep this artifact for continuity. If it expires or is deleted and no earlier artifact remains, the next run starts a new history. Cancelled runs and runs without results do not add entries.

To try history locally, add `--history-path "$output/history.jsonl"` to the command above. Keep that file between runs and generate a report once per fresh set of results.

### Run against Dev, QA or Staging

`TEST_ENVIRONMENT` defaults to `Local`. The [test configuration](tests/OrderFulfillment.Specs/Config) loads `appsettings.json` first, then `appsettings.<environment>.json`. Environment variables override both. Replace the example values below with your deployment settings.

```powershell
$env:TEST_ENVIRONMENT = "QA"
$env:API_BASE_URL = "https://orders.qa.example.com"
$env:GCP_PROJECT_ID = "your-qa-project"
dotnet test tests/OrderFulfillment.Specs --filter "Category=validOrder"
```

- **API** ? Use an HTTPS URL. Supply `API_TOKEN` if the API requires bearer authentication. Keep tokens out of configuration files.
- **Spanner** ? Use Application Default Credentials with read-only database access. Override `SPANNER_INSTANCE_ID` and `SPANNER_DATABASE_ID` if needed. Inventory scenarios expect the local fixture SKUs, regions and stock conditions.
- **Pub/Sub** ? Grant the test identity permission to publish to the test topics and consume a dedicated audit subscription. Override `ORDERS_SUBMITTED_TOPIC` if needed. Set `DLQ_AUDIT_SUBSCRIPTION` for the dead-letter scenario, which acknowledges only the matching event.
- **Test data** - Use the existing inventory fixtures. The suite creates orders through the public API or the submitted-order topic and only reads Spanner.

### Write database assertions

Pass read queries, including those starting with `WITH`, to [SpannerQueryRunner.QueryAsync&lt;T&gt;](tests/OrderFulfillment.Specs/Database/SpannerQueryRunner.cs) with an optional `SpannerParameterCollection`. Match [model properties](tests/OrderFulfillment.Specs/Models/SpannerTables) to column names or SQL aliases. Each poll opens a fresh read-only transaction.

---

## Environment Variables

| Variable | Docker Compose Value | Local Host Value | Purpose |
| :--- | :--- | :--- | :--- |
| `GCP_PROJECT_ID` | `local-enterprise-project` | `local-enterprise-project` | Target GCP project ID for emulators |
| `PUBSUB_EMULATOR_HOST` | `pubsub-emulator:8085` | `localhost:8085` | Pub/Sub emulator gRPC endpoint |
| `SPANNER_EMULATOR_HOST` | `spanner-emulator:9010` | `localhost:9010` | Cloud Spanner emulator gRPC endpoint |
| `ASPNETCORE_URLS` | `http://+:8080` | `http://localhost:5000` | Listening URL for `OrderIngest.Api` |
