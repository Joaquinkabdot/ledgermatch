# LedgerMatch

[![CI](https://github.com/Joaquinkabdot/ledgermatch/actions/workflows/ci.yml/badge.svg)](https://github.com/Joaquinkabdot/ledgermatch/actions/workflows/ci.yml)

**Payment reconciliation API for small businesses, built with C# 12 / .NET 8, ASP.NET Core, EF Core 8 and PostgreSQL.**

A small business issues invoices and receives bank transfers. Matching one against the other is usually done by
hand in a spreadsheet: someone reads `TRANSF FRA 2026/0040` or `Factura nº 42` in the bank statement, looks up the
invoice and ticks it off. Customers pay two invoices with one transfer, pay half now and half later, pay a bit too
much, or the bank truncates the payer's name.

LedgerMatch imports bank statements (CSV exports or ISO 20022 camt.053 XML), runs an explainable, rule-based
reconciliation engine over the incoming payments, and tells accounting which invoices are **paid, partially paid,
overpaid or still open**. Confident matches are applied automatically; uncertain ones become suggestions that a
person confirms or rejects.

## Features

- **Statement import** (`multipart/form-data`): CSV with automatic delimiter detection (`,` `;` tab), English and
  Spanish column names (`Fecha;Importe;Concepto`…), Spanish and international number formats (`1.234,56`,
  `1,234.56`, `89,90-`, `(12,00)`), UTF-8 or Latin-1; or camt.053 (`.001.02` to `.001.08`). Imports are atomic and
  report every invalid line.
- **Idempotent imports**: the SHA-256 of the file is stored under a unique index, so re-uploading the same export
  (even concurrently) returns the original import instead of duplicating transactions.
- **Reconciliation engine**: four ordered rules, each with a documented confidence score; auto-accept threshold,
  payment window and search bounds are configurable.
- **Human in the loop**: list suggestions, confirm or reject them (rejected pairs are never proposed again), or
  allocate an unmatched payment manually.
- **Reporting**: count and totals per invoice status and per transaction status, outstanding and overpaid amounts.
- **Production concerns**: RFC 7807 `ProblemDetails` for every error, FluentValidation, pagination, API-key
  authentication, OpenAPI/Swagger UI, `/health` with a database check, structured JSON logging (Serilog),
  optimistic concurrency (PostgreSQL `xmin`), a PostgreSQL advisory lock that serialises reconciliation runs,
  XXE-safe XML parsing, `decimal` for every amount.
- **Delivery**: multi-stage Dockerfile (non-root runtime image), `docker compose` stack, GitHub Actions CI that
  builds with warnings as errors, checks that migrations match the model, runs unit and Testcontainers-based
  integration tests and builds the image.

## Architecture

```mermaid
flowchart LR
    client["API client<br/>(accounting UI, scripts)"] -->|"HTTPS + X-Api-Key"| endpoints

    subgraph api["LedgerMatch.Api (ASP.NET Core 8)"]
        endpoints["Minimal API endpoint groups<br/>customers · invoices · statements<br/>reconciliation · matches · reports"]
        services["Application services<br/>StatementImportService<br/>ReconciliationService<br/>MatchDecisionService"]
        endpoints --> services
    end

    subgraph domain["LedgerMatch.Domain (no dependencies)"]
        engine["ReconciliationEngine<br/>ordered IMatchingRule list"]
        model["Entities and invariants<br/>Customer · Invoice · BankStatement<br/>BankTransaction · Match"]
    end

    subgraph infra["LedgerMatch.Infrastructure"]
        parsers["Statement parsers<br/>CSV · camt.053"]
        ef["EF Core DbContext<br/>+ code-first migrations"]
    end

    services --> engine
    services --> model
    services --> parsers
    services --> ef
    ef --> pg[("PostgreSQL 16")]
```

| Project | Responsibility |
| --- | --- |
| `src/LedgerMatch.Domain` | Entities with private setters and behaviour (`Invoice.ApplyPayment`, `Match.Confirm`…), text normalisation (names, IBANs, invoice references) and the pure reconciliation engine. No NuGet dependencies, no I/O, no clock. |
| `src/LedgerMatch.Infrastructure` | `LedgerMatchDbContext`, entity configurations, migrations (snake_case schema) and the statement parsers. |
| `src/LedgerMatch.Api` | Endpoints grouped by feature (`Features/<Feature>`), validators, application services, auth, ProblemDetails mapping, OpenAPI, health checks, logging. |
| `tests/LedgerMatch.UnitTests` | Rules, engine, normalisers, parsers and domain invariants. |
| `tests/LedgerMatch.IntegrationTests` | The real API (`WebApplicationFactory<Program>`) against a real PostgreSQL started by Testcontainers, with the real migrations. |

### Data model

```mermaid
erDiagram
    CUSTOMER ||--o{ INVOICE : "is billed"
    BANK_STATEMENT ||--|{ BANK_TRANSACTION : contains
    BANK_TRANSACTION ||--o{ MATCH : "is allocated by"
    INVOICE ||--o{ MATCH : "is paid by"

    CUSTOMER { uuid id string name string normalized_name string iban }
    INVOICE { uuid id string number date issue_date date due_date numeric amount numeric paid_amount string status }
    BANK_STATEMENT { uuid id string file_name char64 content_hash "unique" string format }
    BANK_TRANSACTION { uuid id date booking_date numeric amount string counterparty_name string counterparty_iban string remittance_info string status }
    MATCH { uuid id numeric amount string rule numeric confidence string status bool confirmed_by_user }
```

A `Match` allocates an amount of one transaction to one invoice. A transfer that pays three invoices produces three
matches; an invoice paid in two instalments has two. An invoice's `paid_amount` is the sum of its **accepted**
matches, and its status follows from it: `Open` → `PartiallyPaid` → `Paid`, or `Overpaid` when more money arrived
than was invoiced.

## How matching works

Every run loads the `Unmatched` incoming transactions and the `Open`/`PartiallyPaid` invoices, and hands them to
`ReconciliationEngine`, a pure function of its input. Transactions are processed in booking-date order and offered
to the rules **in order; the first rule that matches wins**. A proposal whose confidence is at least
`AutoAcceptThreshold` (default **0.85**) is accepted immediately and reduces the invoice balance for the rest of
the run, so two payments can never settle the same invoice twice. Anything below the threshold is stored as a
suggestion and changes nothing until a person confirms it.

```mermaid
flowchart TD
    tx["Incoming transaction"] --> r1{"1. Invoice reference<br/>in the remittance text?"}
    r1 -- yes --> p["Proposal + confidence"]
    r1 -- no --> r2{"2. Known payer and one open invoice<br/>with exactly this amount?"}
    r2 -- yes --> p
    r2 -- no --> r3{"3. Known payer and 2..N open invoices<br/>that add up exactly?"}
    r3 -- yes --> p
    r3 -- no --> r4{"4. Similar payer name and<br/>an invoice with this amount?"}
    r4 -- yes --> p
    r4 -- no --> u["Stays Unmatched<br/>(manual match possible)"]
    p --> t{"confidence ≥ threshold?"}
    t -- yes --> a["Accepted: invoice balance updated"]
    t -- no --> s["Suggested: waits for confirm / reject"]
```

**Payer identification** (rules 2 and 3): first by IBAN (electronic format, so `ES91 2100…` equals `ES912100…`),
then by exact normalised name: upper case, no accents, no punctuation and no legal suffix, so
`DISTRIBUCIONES LEVANTE, S.L.` equals `Distribuciones Levante SL`.

| # | Rule | When it applies | Confidence |
| --- | --- | --- | --- |
| 1 | `InvoiceReference` | The remittance text mentions invoices: `FRA 2026/0042`, `INV-2026-0042`, `Factura nº 42`, `INV-42`, `fras. 41, 42 y 43`. Dates (`21/11/2026`, `2026-11-28`) and amounts (`2026.50`) are not mistaken for references. A short reference without a year (`INV-42`) that fits several invoices is disambiguated by the payer. The amount is spread over the referenced invoices, oldest due date first; any excess goes to the last one (overpayment). | 1.00 full reference + exact amount · 0.90 full reference, different amount (partial or overpayment) · 0.90 short reference + exact amount · 0.60 short reference from an unknown payer with a different amount |
| 2 | `ExactAmountSameCustomer` | Payer identified, and one of its open invoices has an outstanding balance equal to the amount, booked between the issue date and due date + 60 days. | 0.95 by IBAN · 0.90 by name · 0.70 if several invoices qualify (the most overdue one is suggested) |
| 3 | `MultiInvoiceSubsetSum` | Payer identified, and a combination of 2 to 4 of its 12 oldest open invoices adds up exactly to the amount. The search is bounded (at most C(12,2) + C(12,3) + C(12,4) = 781 combinations) and stops at the second solution. | 0.90 by IBAN · 0.85 by name · 0.65 if more than one combination fits |
| 4 | `FuzzyName` | The payer name is only similar to a customer (Jaro-Winkler, word-order insensitive, at least 0.80), and that customer has an invoice with exactly this amount. Typical case: the bank truncated `PANADERIA ARTESANA MARTINEZ` to `PANADERIA ARTESANA MARTIN`. | similarity × 0.80, so it never reaches the default threshold: always a suggestion |

Rejecting a suggestion records the pair, and the engine skips it in later runs; the transaction goes back to
`Unmatched` and may still be matched by another rule or by hand. Debits are stored (status `Ignored`) but never
reconciled against receivables.

## Running it

### With Docker Compose

```bash
docker compose up --build
```

The API listens on <http://localhost:8080> (Swagger UI at <http://localhost:8080/swagger>) and applies the
migrations on startup. The default API key is `local-development-key-not-a-secret`; copy `.env.example` to `.env`
to change it and the database password.

To load the sample data, import the sample statement and reconcile it in one go (requires `curl` and `jq`):

```bash
./samples/demo.sh
```

### Locally with the .NET SDK

Requirements: .NET 8 SDK (or newer SDK with the .NET 8 runtime) and a PostgreSQL instance. The `Development`
settings expect `Host=localhost;Database=ledgermatch;Username=ledgermatch;Password=ledgermatch`, which is what the
compose file exposes:

```bash
docker compose up -d postgres
dotnet run --project src/LedgerMatch.Api        # http://localhost:5080/swagger
```

Migrations are applied automatically in `Development`. To manage them yourself:

```bash
dotnet tool restore
dotnet ef database update --project src/LedgerMatch.Infrastructure --startup-project src/LedgerMatch.Api \
  --connection "Host=localhost;Database=ledgermatch;Username=ledgermatch;Password=ledgermatch"
```

### Configuration

Everything is configured through `appsettings.json` and can be overridden with environment variables (`__` as
separator). Production settings ship empty and the app refuses to start without them.

| Setting | Environment variable | Default |
| --- | --- | --- |
| `ConnectionStrings:LedgerMatch` | `ConnectionStrings__LedgerMatch` | none (required) |
| `Authentication:ApiKey` | `Authentication__ApiKey` | none (required, at least 16 characters) |
| `Database:MigrateOnStartup` | `Database__MigrateOnStartup` | `false` (`true` in Development and compose) |
| `Swagger:Enabled` | `Swagger__Enabled` | `false` (always on in Development) |
| `Reconciliation:AutoAcceptThreshold` | `Reconciliation__AutoAcceptThreshold` | `0.85` |
| `Reconciliation:PaymentWindowDaysAfterDue` | `Reconciliation__PaymentWindowDaysAfterDue` | `60` |
| `Reconciliation:MaxSubsetCandidates` | `Reconciliation__MaxSubsetCandidates` | `12` |
| `Reconciliation:MaxInvoicesPerPayment` | `Reconciliation__MaxInvoicesPerPayment` | `4` |
| `Reconciliation:MinNameSimilarity` | `Reconciliation__MinNameSimilarity` | `0.80` |

## API by example

All `/api` endpoints require the `X-Api-Key` header; `/health` is anonymous.

```bash
export API=http://localhost:8080 KEY=local-development-key-not-a-secret
```

Create a customer and an invoice:

```bash
curl -s -X POST $API/api/customers -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' \
  -d '{"name":"Construcciones Peña S.L.","iban":"ES91 2100 0418 4502 0005 1332"}'

curl -s -X POST $API/api/invoices -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' \
  -d '{"number":"2026/0040","customerId":"<customer id>","issueDate":"2026-10-01","dueDate":"2026-10-31","amount":1210.00}'
```

Import a statement (`201 Created`; uploading the same file again returns `200` with `"alreadyImported": true`):

```bash
curl -s -X POST $API/api/statements -H "X-Api-Key: $KEY" -F "file=@samples/statement-2026-11.csv"
```

Reconcile, then review what needs a human decision:

```bash
curl -s -X POST $API/api/reconciliation/runs -H "X-Api-Key: $KEY"
curl -s "$API/api/matches/suggestions?page=1&pageSize=20" -H "X-Api-Key: $KEY"
curl -s -X POST $API/api/matches/<match id>/confirm -H "X-Api-Key: $KEY"   # or /reject
```

Allocate an unmatched payment by hand, and get the report:

```bash
curl -s -X POST $API/api/matches -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' \
  -d '{"transactionId":"<transaction id>","invoiceId":"<invoice id>","amount":150.00}'
curl -s $API/api/reports/reconciliation -H "X-Api-Key: $KEY"
```

| Method | Route | Purpose |
| --- | --- | --- |
| `GET` `POST` | `/api/customers` | List (paged, `search`) / create customers |
| `GET` `PUT` | `/api/customers/{id}` | Read / update a customer |
| `GET` `POST` | `/api/invoices` | List (paged, `status`, `customerId`) / create invoices |
| `GET` | `/api/invoices/{id}` | Invoice with all its matches |
| `GET` `POST` | `/api/statements` | List statements / upload a statement (`file` form field, max 5 MB) |
| `GET` | `/api/transactions` | List transactions (paged, `status`, `statementId`) |
| `POST` | `/api/reconciliation/runs` | Run the engine; `409` if a run is already in progress |
| `GET` | `/api/matches/suggestions` | Pending suggestions, highest confidence first |
| `GET` | `/api/matches/{id}` | One match |
| `POST` | `/api/matches/{id}/confirm` · `/reject` | Decide on a suggestion; `409` if already decided |
| `POST` | `/api/matches` | Manual match |
| `GET` | `/api/reports/reconciliation` | Totals per invoice and transaction status |
| `GET` | `/health` | Liveness + database connectivity (JSON) |

Errors are `application/problem+json`: `400` validation errors (per field), `401` missing or wrong key, `404`,
`409` business-rule or concurrency conflicts, `422` unreadable statements (with the list of bad lines).

## Tests

```bash
dotnet test
```

The integration tests use Testcontainers. On a machine without a running Docker daemon they are reported as
skipped (`[IntegrationFact]` / `[IntegrationTheory]`, see `tests/LedgerMatch.IntegrationTests/Infrastructure/DockerEnvironment.cs`)
so the unit tests still run. On CI (`CI=true`) they are never skipped: no Docker means a failed build.

Measured results (numbers copied from real runs, not estimates):

- **CI** ([run 46106024020](https://github.com/Joaquinkabdot/ledgermatch/actions/runs/46106024020), `ubuntu-latest`,
  .NET 8 SDK): **211 unit tests passed** (VSTest-reported duration 151 ms) and **28 integration tests passed**
  (VSTest-reported duration 1 s), 0 failed, 0 skipped.
- **Locally** (Windows 11, .NET SDK 9.0.102 running the `net8.0` tests): the same 211 unit tests pass;
  `dotnet test tests/LedgerMatch.UnitTests -c Release --no-build` took 74 s wall-clock, of which the test run itself
  reported 3 s (the rest is VSTest start-up and discovery). The integration tests need Docker, which was not
  available on that machine, so they were only run in CI.

- **Unit tests** (`tests/LedgerMatch.UnitTests`): every rule in isolation, rule ordering and auto-accept behaviour
  of the engine, the bounded subset search, the reference extractor (noisy remittance texts, dates and amounts that
  must not match), name and IBAN normalisation (including mod-97 validation), Jaro-Winkler against published
  reference values, the CSV and camt.053 parsers (formats, encodings, error reporting, XXE), and the domain
  invariants (status transitions, final decisions, guards).
- **Integration tests** (`tests/LedgerMatch.IntegrationTests`): start PostgreSQL 16 with Testcontainers (Docker
  required), host the API with `WebApplicationFactory<Program>`, apply the real migrations and exercise it over
  HTTP: auth, validation, pagination, idempotent and concurrent imports, the full reconciliation of the sample
  statement (asserting each invoice's resulting status and the report totals), confirm/reject/manual flows,
  concurrent runs and the camt.053 follow-up statement.

## Technical decisions and trade-offs

- **Minimal APIs with endpoint groups instead of controllers.** Each feature folder owns its routes, contracts,
  validators and service, which keeps related code together and avoids controller base-class ceremony.
  `TypedResults` with `Results<…>` return types give compile-time-checked responses and accurate OpenAPI metadata.
  Controllers would be the better fit for a large API that leans on MVC filters, model binding conventions or
  API versioning packages built around them.
- **A pure domain engine.** `ReconciliationEngine` takes plain records and returns proposals, with no EF Core, clock
  or logging inside. That is what makes the rules cheap to test exhaustively and safe to change; the application
  service is the only place that knows about persistence and transactions.
- **Rules over machine learning.** Accounting needs to know *why* an invoice was marked as paid. Every match stores
  the rule and confidence that produced it, and uncertain cases are routed to a person instead of guessed.
- **`decimal` everywhere** (`numeric(18,2)` in PostgreSQL). The subset search compares exact sums; with `double`,
  `0.10 + 0.20 != 0.30`.
- **No repository layer.** `DbContext` already is a unit of work with repositories; handlers query it directly with
  projections (`Select` into response records), and behaviour lives on the entities.
- **Concurrency.** Invoices, transactions and matches use PostgreSQL's `xmin` as an optimistic concurrency token
  (conflicting writes return `409`), and reconciliation runs take a transaction-scoped advisory lock
  (`pg_try_advisory_xact_lock`), so two simultaneous runs cannot allocate the same payment twice.
- **Idempotency by content hash.** Banks often let users download the same statement several times. The SHA-256 is
  checked first and backed by a unique index, which also covers two identical uploads racing each other.
- **API key instead of JWT.** The intended clients are back-office tools and scripts; a constant-time compared key
  keeps the demo self-contained. The fallback authorization policy means a new endpoint is protected by default.
  Plugging in JWT bearer or OpenID Connect later only touches `AddApiKeyAuthentication`.
- **Single currency.** Everything is EUR and imports in other currencies are rejected rather than half-supported.
- **Whole run in memory.** A run loads all unmatched transactions and open invoices. That is fine for the volumes of
  a small business (thousands of rows), but would need batching per customer or per statement at larger scale.
- **FluentAssertions is pinned to 7.x**, the last Apache-2.0 licensed major version.

## What I would do next

- Background reconciliation after each import (outbox + hosted worker) instead of an explicit run endpoint.
- An audit trail of who confirmed or rejected each match (requires user identities, i.e. JWT/OIDC).
- More bank formats (Norma 43 / AEB43, still common in Spain) behind the existing parser interface.
- Learning from decisions: when a user confirms a fuzzy match, store the payer alias or IBAN on the customer so the
  next payment is matched by rule 2.
- Undo for accepted matches, and invoice credit notes.
- OpenTelemetry traces and metrics (match rate per rule, suggestions waiting).
