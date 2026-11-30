# Mini Invoice API

[![CI](https://github.com/wasuwe/mini-invoice-api/actions/workflows/ci.yml/badge.svg)](https://github.com/wasuwe/mini-invoice-api/actions/workflows/ci.yml)

## 🚀 Live demo

**https://mini-invoice-api.vercel.app** · API docs: **[/swagger](https://mini-invoice-api.vercel.app/swagger)**

Sign in with one click as any role, or use one of these accounts (password `Demo@1234`):

| Role | Email | Can do |
| --- | --- | --- |
| Admin | `admin@demo.local` | Everything, incl. products and users |
| Accountant | `accountant@demo.local` | Issue invoices, record payments, void, credit notes, reports |
| Sales | `sales@demo.local` | Customers and draft invoices |
| Auditor | `auditor@demo.local` | Read everything, change nothing |

| Dashboard | Thai tax-invoice PDF |
| --- | --- |
| [![Dashboard with sales by month, receivables, AR aging and latest invoices](docs/media/invoice-dashboard.png)](docs/media/invoice-dashboard.png) | [![Invoice / tax invoice PDF with VAT and the total in Thai words](docs/media/invoice-pdf.png)](docs/media/invoice-pdf.png) |

Try: the dashboard (sales, receivables, AR aging) → open an invoice → download the Thai tax-invoice PDF → record a payment → see the audit trail name who did it.

> Demo data is shared by every visitor; please don't enter real information. The demo runs on Vercel with a Neon Postgres database ([how](docs/deploy-vercel.md)).

## About

An invoicing system for Thai businesses built with ASP.NET Core (.NET 10): customers and products, VAT-inclusive/exclusive invoices with withholding tax, monthly document numbering, idempotent payments, credit notes, a sales tax report and a Thai tax-invoice PDF. In production mode transactional data lives in SQL Server and the audit trail in MongoDB; the public demo runs the same code on Postgres.

## Quick start

Requirements: Docker Desktop.

```bash
git clone https://github.com/wasuwe/mini-invoice-api.git
cd mini-invoice-api
docker compose up --build
```

Then open:

| URL | What |
| --- | --- |
| http://localhost:8080/swagger | Swagger UI |
| http://localhost:8080/health/live | Liveness (process is up) |
| http://localhost:8080/health/ready | Readiness (SQL Server + MongoDB reachable) |

The database schema is created automatically by EF Core migrations on startup, and an empty database is filled with Thai sample data: 4 customers, 5 products and invoices in every status (draft, issued, partly paid, paid, void). Set `SEED_SAMPLE_DATA=false` in `.env` to start empty.

`src/MiniInvoice.Api/MiniInvoice.Api.http` walks through the whole flow (customer → product → draft → issue → idempotent payment → audit → void/deactivate). Open it in Visual Studio, Rider or VS Code with the REST Client extension and run the requests top to bottom. The SQL Server password in `docker-compose.yml` is a local-only default; copy `.env.example` to `.env` to change it.

## Running locally without the API container

```bash
docker compose up -d sqlserver mongo

cd src/MiniInvoice.Api
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:SqlServer" "Server=localhost,1433;Database=MiniInvoice;User Id=sa;Password=Local_Dev_Passw0rd!;TrustServerCertificate=True"
dotnet user-secrets set "Mongo:ConnectionString" "mongodb://localhost:27017"
dotnet run
```

## Tests

```bash
dotnet test                                   # everything
dotnet test tests/MiniInvoice.UnitTests       # no Docker needed
dotnet test tests/MiniInvoice.IntegrationTests  # needs Docker (Testcontainers)
```

Integration tests start real SQL Server and MongoDB containers with Testcontainers instead of using an in-memory provider, so SQL behaviour (transactions, `rowversion`, constraints) is tested for real.

## Architecture

```
Api ──calls──▶ Application ──uses──▶ Domain
                    ▲
                    │ implements interfaces
             Infrastructure
               │        │
          SQL Server   MongoDB
```

| Project | Responsibility |
| --- | --- |
| `MiniInvoice.Domain` | Entities, enums and business rules (VAT, document status). No data-access dependencies. |
| `MiniInvoice.Application` | Use-case services, DTOs, validators and the interfaces Infrastructure implements. |
| `MiniInvoice.Infrastructure` | EF Core `DbContext`, migrations, MongoDB audit log. |
| `MiniInvoice.Api` | Controllers, middleware, startup. |

The dependency rule is enforced by `tests/MiniInvoice.UnitTests/Architecture/LayerDependencyTests.cs`.

## Tech stack

| Layer | Choice | Why |
| --- | --- | --- |
| Runtime | .NET 10 (LTS) | Current long-term support release. |
| Web | ASP.NET Core Web API (controllers) | Familiar, explicit routing and filters. |
| Primary database | SQL Server 2022 | Invoices need ACID transactions. |
| ORM | EF Core 10 + migrations | Schema versioning and optimistic concurrency via `rowversion`. |
| Audit store | MongoDB 7 | Audit entries have a flexible shape. |
| Validation | FluentValidation | Rules live outside controllers and are unit-testable. |
| Logging | Serilog (JSON to console) | Structured logs. |
| PDF | QuestPDF (Community license) + Sarabun font (SIL OFL 1.1, embedded) | Renders Thai text correctly in a container, with no system fonts required. QuestPDF's Community license is free for individuals, open source and companies under USD 1M revenue. |
| Tests | xUnit, FluentAssertions, Testcontainers | Fast unit tests plus integration tests on real databases. |

## Conventions

- Money is `decimal` in C# and `decimal(18,2)` in SQL; rounding is `MidpointRounding.AwayFromZero` per line, then summed.
- Times are stored in UTC as `DateTimeOffset`; document-number months follow Thai local time (UTC+7).
- Document numbers are assigned when a document is issued (`POST /api/v1/invoices/{id}/issue`), not when the draft is created. Format `INV-yyyyMM-0001`; the counter restarts each Thai-time month and is advanced with `MERGE ... WITH (HOLDLOCK)` in the same transaction as the issue, so a failed issue gives its number back (no gaps, no duplicates).
- VAT is calculated once on the document subtotal (exclusive: added on top; inclusive: `total × 7/107` extracted). Withholding tax is a percentage of the pre-VAT amount.
- Invoices copy the customer's details and each product's description, unit and price when the draft is saved, so later edits to customers or products do not change existing invoices.
- A customer or product that is used on an invoice cannot be deleted (409); deactivate it instead (`POST .../{id}/deactivate`). Inactive ones cannot be put on new drafts.
- Errors are returned as ProblemDetails (RFC 9457).
- `GET /api/v1/invoices/{id}/pdf` renders a Thai invoice / tax invoice (A4) with seller and buyer tax IDs and branches, VAT, withholding tax and the total in Thai words. Dates are printed in the Buddhist Era, as Thai documents customarily are. Drafts and void invoices carry a watermark. The seller block comes from the `Seller` configuration section (the defaults describe a fictional company).
- `POST /api/v1/invoices/{id}/payments` requires an `Idempotency-Key` header (e.g. a new UUID per payment). Retrying with the same key and body returns the original payment with `Idempotent-Replayed: true`; the same key with a different body returns 422. The key is saved in the same transaction as the payment, so concurrent retries still record one payment.
- Each payment gets a receipt number (`RC-yyyyMM-0001`) from the same sequence mechanism as invoices. An invoice becomes `Paid` when the balance reaches zero.
- Only issued invoices without payments can be voided; a void invoice keeps its document number.
- Audit entries (`GET /api/v1/invoices/{id}/audit`) use a transactional outbox. Each entry is saved to the SQL `AuditOutbox` table in the same transaction as the change it describes, so it commits or rolls back with that change. A background dispatcher then copies it to MongoDB, and a unique `messageId` makes re-sending harmless. If MongoDB is down, entries wait in the outbox and nothing is lost. Reads merge MongoDB with pending outbox rows, so a new entry shows up as soon as its transaction commits.
- Credit notes (`POST /api/v1/invoices/{id}/credit-notes`, `CN-yyyyMM-0001`) reduce an issued invoice by an amount that includes VAT. The balance becomes amount due − paid − credited. Withholding tax is not recalculated.
- `GET /api/v1/reports/sales-tax?period=yyyyMM[&format=csv]` is the monthly output-tax report. Void invoices are kept with zero amounts, and credit notes appear as negative rows.
- Routes are versioned under `/api/v1/` and every list endpoint is paged.
- Secrets come from environment variables or `dotnet user-secrets`, never from committed files.

## Roadmap

- [x] Project skeleton, Docker Compose, health checks, CI
- [x] Customers and products (CRUD, validation, paging, ProblemDetails)
- [x] Draft invoices (VAT 7% inclusive/exclusive, withholding tax, line discounts)
- [x] Issuing and document numbering (`DocumentSequence`, concurrency)
- [x] Payments with `Idempotency-Key`, voiding, MongoDB audit log
- [x] Seed data and `.http` samples
- [x] Free demo on Vercel: https://mini-invoice-api.vercel.app (web UI), /swagger (API) (demo mode on a shared Neon Postgres database with sample data). Real databases (Azure SQL free + Atlas free) are also documented; see [docs/deploy-vercel.md](docs/deploy-vercel.md)
- [ ] AWS deployment: Terraform for ECS Fargate + RDS SQL Server + MongoDB Atlas is in [`infra/`](infra/README.md) (validated, not yet applied)

## Author

Built by Wasu W. ([@wasuwe](https://github.com/wasuwe)).
