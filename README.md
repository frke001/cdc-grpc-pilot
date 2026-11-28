# CdcGrpcPilot

Pilot implementation of consumer-driven contract tests for gRPC on .NET 10. The mechanism runs as ordinary `dotnet test` projects. There is no native library, no plugin process, and no external contract server.

This repository is the companion code for that pilot. It is not a published library. One consumer, `OrderingService`, and one provider, `InventoryService`, share a single gRPC boundary. The domain is a small in-memory catalog used to exercise the boundary.

A Protobuf file fixes message structure and method signatures. It does not fix the meaning of a response. The pilot records what the consumer actually calls, then replays that record against the real provider.

## Layout

| Project | Role |
|---------|------|
| `InventoryService` | Provider. Owns the catalog, stock, and reservations. |
| `OrderingService` | Consumer. HTTP storefront. Reaches stock only through gRPC. |
| `CdcGrpcPilot.Cdc` | Mechanism: gRPC mock, contract document, replay, and comparison. |
| `CdcGrpcPilot.ContractTests` | Phase 1. Consumer tests declare interactions and write the contract. |
| `CdcGrpcPilot.ProviderVerificationTests` | Phase 2. Replays the contract against the provider. |
| `CdcGrpcPilot.ProviderTests` | The provider team's own tests. They do not read the contract. |

```
HTTP client  →  OrderingService (HTTP, :5101)
                    │
                    │  gRPC / HTTP/2
                    ▼
                InventoryService (:5100)
```

Each service keeps its own `Protos/inventory.proto` and generates code from that file. The consumer copy is the schema the consumer still builds against. The provider copy is the schema the provider team proposes. That split simulates provider versioning. It is not a claim about how schemas should be stored in production.

The contract written by phase 1 is `contracts/ordering-inventory.json`. It names the consumer and the provider and lists interactions: method, request, expected status, and, on success, the response fields the consumer read. The file is not a Pact document.

Generated C# types from either proto live in `CdcGrpcPilot.Inventory.Contracts`.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Docker](https://docs.docker.com/get-docker/) to run both services together
- [Buf CLI](https://buf.build/docs/installation/) for the schema check only

From this folder:

```powershell
dotnet build CdcGrpcPilot.slnx
```

## Checks

Run them in this order. Each one answers a different question.

### 1. Schema

`buf.yaml` in both services selects the `WIRE` category. The command compares the provider's proposed schema with the consumer's schema. It does not call the service.

```powershell
buf breaking .\InventoryService --against .\OrderingService
```

Exit code 0 means no breaking wire change. A renamed method can still pass, because the method name is not part of the message encoding.

### 2. Provider tests

These tests belong to the provider. `WebApplicationFactory` hosts `InventoryService` in-process and a gRPC client calls that host. Responses are not mocked. `OrderingService` is not started. The suite asserts the provider's own rules (status codes, catalog fields, reservation outcome) and ignores `contracts/ordering-inventory.json`.

```powershell
dotnet test CdcGrpcPilot.ProviderTests
```

### 3. Contract phase 1

Consumer tests start a gRPC mock derived from the consumer schema and point the generated client at it. The mock answers only a declared interaction, and only once. The contract file is written after every declared interaction has been called. An expectation the consumer code never exercises cannot enter the file.

```powershell
dotnet test CdcGrpcPilot.ContractTests
```

A green run rewrites `contracts/ordering-inventory.json`.

### 4. Contract phase 2

The verifier loads that file and replays each interaction against `InventoryService`, as a separate test. The call is built from the contract and the consumer schema, not from a client generated from the provider's proposed schema.

```powershell
dotnet test CdcGrpcPilot.ProviderVerificationTests
```

If nothing is listening on `http://localhost:5100`, the fixture starts the Debug build of `InventoryService` (`InventoryService/bin/Debug/net10.0`). Run the provider tests, or `dotnet build InventoryService`, before this project so that binary exists. If port 5100 is already taken, the fixture uses the process that is already there. Override the address with `CDC_PROVIDER_ADDRESS`.

Phase 1 alone says something only about the consumer. Phase 2 has nothing to replay without the file phase 1 writes. The contract counts as satisfied only when both phases pass.

`dotnet test CdcGrpcPilot.slnx` runs all three test projects. Prefer the separate commands above when you need phase 1 to refresh the contract before phase 2.

## Run the services

Both services, with Ordering calling Inventory over the Compose network:

```powershell
docker compose up --build
```

Inventory listens on `http://localhost:5100`. Ordering listens on `http://localhost:5101` and uses `http://inventory:5100` inside the network. Schema checks and `dotnet test` stay on the host. They are not part of the images: provider tests host the service in-process, and phase 2 starts the Debug build itself.

To run them without Docker, start the provider first:

```powershell
dotnet run --project InventoryService
```

Then, in a second terminal:

```powershell
dotnet run --project OrderingService
```

| Service | Role | Address |
|---------|------|---------|
| `InventoryService` | Catalog, stock, reservations | `http://localhost:5100` (HTTP/2) |
| `OrderingService` | Storefront | `http://localhost:5101` |

Ordering reads the provider address from `Inventory:Address` in `OrderingService/appsettings.json`. Sample HTTP calls are in `OrderingService/OrderingService.http`.

Scalar is on in Development (`appsettings.Development.json`) and off otherwise. When it is on: `http://localhost:5101/scalar` and `/openapi/v1.json`.

Stock is in memory. A restart restores the seed.

| `product_id` | Name | Quantity |
|--------------|------|----------|
| `laptop-001` | Laptop Pro 14 | 8 |
| `mouse-002` | Wireless Mouse | 25 |
| `dock-003` | USB-C Dock | 3 |
| `keyboard-004` | Mechanical Keyboard | 12 |

### HTTP API

| Method | Path | What it does |
|--------|------|----------------|
| `GET` | `/catalog` | Full catalog |
| `GET` | `/products/{productId}` | Product and current stock |
| `GET` | `/products/{productId}/watch?updateCount=3` | Repeated stock snapshots |
| `POST` | `/orders` | Reserve stock for an order |
| `POST` | `/orders/cancel` | Release a reservation |
| `POST` | `/stock/adjust` | Apply a batch of quantity deltas |
| `POST` | `/reservations/sync` | Stream reserve and release events |

```http
POST http://localhost:5101/orders
Content-Type: application/json

{
  "orderId": "order-100",
  "productId": "laptop-001",
  "quantity": 1
}
```

Unknown product returns **404**. A missing id or a non-positive quantity returns **400**. Not enough stock returns **422** with `success: false`: the call succeeded and the reservation did not. A stock adjustment that would go negative returns **409**.

### gRPC API

`InventoryService` implements `inventory.Inventory`.

- Unary: `GetProduct`, `GetProductStock`, `ReserveStock`, `ReleaseStock`
- Server streaming: `ListProducts`, `WatchStock`
- Client streaming: `AdjustStock`
- Bidirectional: `SyncReservations`

| Status | When |
|--------|------|
| `NOT_FOUND` | Unknown product or reservation |
| `INVALID_ARGUMENT` | Missing id, or `quantity <= 0` |
| `FAILED_PRECONDITION` | A stock adjustment would go negative |
| `OK` with `success = false` | Reservation refused because of quantity |

The recorded contract covers the unary calls the consumer tests exercise. Streaming methods are part of the service and of the provider tests. They are not part of the contract file.

On a successful interaction the contract stores only the fields the consumer read. Extra fields on the provider are ignored. Removing, moving, or retyping a field the consumer reads fails phase 2.

## Where this goes next

The pilot stays one solution so the mechanism and the sample domain can be read together. The intended product is a library named `CdcGrpc`, split into core, consumer, and provider packages, plus a store for contracts addressed by consumer, provider, and version. That split, provider states, and streaming interactions are not in this repository.

Recorded outcomes of the eight provider changes are in [RESULTS.md](RESULTS.md). Each change is a branch named `test/main/eN-...`, starting from `test/main/e0-baseline`.

Use of this code is governed by the [MIT license](LICENSE). Citation metadata for the software is in [CITATION.cff](CITATION.cff).
