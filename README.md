# Drugs 4U Prescription Management API (Clean Architecture)

COMP70047 Enterprise Systems MSc project — ASP.NET Core 10 Web API built with **Clean Architecture** and implementing the complete [OpenAPI 3.1 contract](https://github.com/EnterpriseSystems-2026/prescription-management-docs/blob/main/03-system-design/contracts/openapi.yaml), [Logical Data Dictionary](https://github.com/EnterpriseSystems-2026/prescription-management-docs/blob/main/03-system-design/erd/Data-dictionary.md), [Database Conventions](https://github.com/EnterpriseSystems-2026/prescription-management-docs/blob/main/03-system-design/contracts/Database-conventions.md), and four-role access matrix.

## Solution Architecture

```text
src/
├── PrescriptionManagement.Domain/          # Entities, controlled codes, domain rules (zero dependencies)
├── PrescriptionManagement.Application/     # OpenAPI DTOs, ports/interfaces, authorization guard, use-case services
├── PrescriptionManagement.Infrastructure/  # EF Core 10, MySql.EntityFrameworkCore 10.0.12, configurations, InitialSchema migration
└── PrescriptionManagement.Api/             # Thin /api/v1 endpoints, __Host-pms cookie/CSRF security, ProblemDetails handler
tests/
├── PrescriptionManagement.UnitTests/       # Domain invariants (KAN-4 normalization, BR3 expiry, FEFO, timezones)
└── PrescriptionManagement.IntegrationTests/# End-to-end HTTP tests (KAN-50 four-role matrix, full supply lifecycle, idempotency)
```

## Implemented Endpoints (`/api/v1`)

| Tag | Method & Path | Access |
|---|---|---|
| Health | `GET /health/ready` | Public |
| Staff sessions | `GET /api/v1/session/csrf` | Public |
| Staff sessions | `POST /api/v1/session` | Public (CSRF) |
| Staff sessions | `GET /api/v1/session` | Authenticated staff |
| Staff sessions | `PUT /api/v1/session/workspace` | Authenticated staff (CSRF + `X-Context-Version`) |
| Staff sessions | `POST /api/v1/session/logout` | Authenticated staff (CSRF) |
| Customers | `GET /api/v1/customers/{customerId}` | Counter (verified encounter) |
| Customers | `GET /api/v1/customers/{customerId}/medication-history` | Counter (verified encounter) |
| Inventory | `GET /api/v1/stores/{storeId}/availability` | Counter, Inventory, Manager (scoped), Administrator (all) |
| Inventory | `GET /api/v1/stores/{storeId}/inventory` | Inventory, Manager (scoped), Administrator (all); Counter denied |
| Supply | `POST /api/v1/prescriptions` | Counter |
| Supply | `GET /api/v1/prescriptions/{requestId}` | Counter (opening store) |
| Supply | `PATCH /api/v1/prescriptions/{requestId}` | Counter (opening store) |
| Supply | `POST /api/v1/prescriptions/{requestId}/verifications` | Counter (opening store) |
| Supply | `POST /api/v1/prescriptions/{requestId}/confirm` | Counter (opening store, atomic FEFO + idempotent retry) |
| Supply | `POST /api/v1/prescriptions/{requestId}/cancel` | Counter (opening store) |
| Reporting | `GET /api/v1/reports/prescriptions` | Manager (scoped), Administrator (all) |
| Audit | `GET /api/v1/audit-events` | Administrator (read-only, max 31-day window) |

## Database & Migrations (MySQL 8.4)

To keep the existing `pms_dev` database untouched and avoid migration-history conflicts, this repository targets a separate schema (`pms_v2_dev`) with the exact same physical conventions (`lower_snake_case`, `utf8mb4_0900_bin` opaque IDs, `DATETIME(6)` UTC, restrictive historical foreign keys, and InnoDB `FOR UPDATE` locking reads).

### Configure local secrets (never commit credentials)

```powershell
dotnet user-secrets --project src/PrescriptionManagement.Api set "ConnectionStrings:DefaultConnection" "Server=127.0.0.1;Port=3306;Database=pms_v2_dev;User ID=pms_dev;Password=<YOUR_PASSWORD>;SslMode=Required;"
```

### Apply the initial migration when ready

```powershell
$env:PMS_MIGRATION_CONNECTION = "Server=127.0.0.1;Port=3306;Database=pms_v2_dev;User ID=pms_migrate;Password=<YOUR_MIGRATE_PASSWORD>;SslMode=Required;"
dotnet ef database update --project src/PrescriptionManagement.Infrastructure --startup-project src/PrescriptionManagement.Api
```

## Build & Test

```powershell
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```
