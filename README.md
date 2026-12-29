# Drugs 4U Prescription Management API (Clean Architecture)

COMP70047 Enterprise Systems MSc project — ASP.NET Core 10 Web API built with **Clean Architecture**, implementing the complete [OpenAPI 3.1 contract](https://github.com/EnterpriseSystems-2026/prescription-management-docs/blob/main/03-system-design/contracts/openapi.yaml), [Logical Data Dictionary](https://github.com/EnterpriseSystems-2026/prescription-management-docs/blob/main/03-system-design/erd/Data-dictionary.md), [Database Conventions](https://github.com/EnterpriseSystems-2026/prescription-management-docs/blob/main/03-system-design/contracts/Database-conventions.md), and KAN-50 four-role access matrix.

## Live Hosting & Companion Repositories

| Component | Live URL / Repository | Hosting Tier |
|---|---|---|
| **Clean API (.NET 10)** | https://prescription-management-clean-api.onrender.com/swagger (`/health/ready`, `/openapi/v1.json`) | Render Free (Docker) |
| **Staff Web App (v2)** | https://prescription-management-web-v2.chamara-iresh.workers.dev · [Repo](https://github.com/EnterpriseSystems-2026/prescription-management-web-v2) | Cloudflare Workers Free |
| **Playwright E2E (v2)** | [EnterpriseSystems-2026/prescription-management-e2e-v2](https://github.com/EnterpriseSystems-2026/prescription-management-e2e-v2) | GitHub Actions Free |
| **Cloud Database** | TiDB Cloud Starter (MySQL 8.0-compatible, `eu-central-1`) | TiDB Starter Free (\$0/mo) |

## Solution Architecture

```text
src/
├── PrescriptionManagement.Domain/          # Entities, controlled codes, domain rules (zero dependencies)
├── PrescriptionManagement.Application/     # OpenAPI DTOs, ports/interfaces, authorization guard, use-case services
├── PrescriptionManagement.Infrastructure/  # EF Core 10, MySql.EntityFrameworkCore 10.0.12, configurations, InitialSchema migration, DevDataSeeder
└── PrescriptionManagement.Api/             # Thin /api/v1 endpoints, __Host-pms cookie/CSRF security, ProblemDetails handler
tests/
├── PrescriptionManagement.UnitTests/       # Domain invariants (KAN-4 normalization, BR3 expiry, FEFO, timezones)
└── PrescriptionManagement.IntegrationTests/# End-to-end HTTP tests (KAN-50 four-role matrix, full supply lifecycle, idempotency)
```

## CI/CD & Auto-Deployment (`main`)

- **GitHub Actions (`.github/workflows/ci.yml`):** Automatically runs `dotnet restore`, `dotnet build`, and `dotnet test` on every push to `main`, every PR, and manual `workflow_dispatch` (unlimited free minutes on public repos).
- **Render Blueprint (`render.yaml` + `Dockerfile`):** Automatically rebuilds and deploys the `.NET 10` Docker container to https://prescription-management-clean-api.onrender.com on every push to `main` (zero impact on free tier).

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

## Database, Migrations & Synthetic Seeding

Never commit database credentials. Use `dotnet user-secrets` locally or environment variables:

```powershell
# Apply EF Core migration
$env:PMS_MIGRATION_CONNECTION = "Server=<HOST>;Port=<PORT>;Database=<DB>;User ID=<USER>;Password=<PASSWORD>;SslMode=Required;"
dotnet ef database update --project src/PrescriptionManagement.Infrastructure --startup-project src/PrescriptionManagement.Api

# Seed synthetic development fixtures (11 staff roles, Stores A & B, C001-C004, M101-M105, batches)
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ConnectionStrings__DefaultConnection = $env:PMS_MIGRATION_CONNECTION
dotnet run --project src/PrescriptionManagement.Api -- --seed
```

## Build & Test

```powershell
dotnet restore
dotnet build --no-restore
dotnet test --no-build
```
