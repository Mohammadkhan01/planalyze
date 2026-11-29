# Architecture

FarmOps is a multi-tenant farm profitability app. The backend follows Clean Architecture; dependencies only point inwards.

```
Api  ──►  Application  ◄──  Infrastructure
              │
              ▼
           Domain
```

| Project | Responsibility |
| --- | --- |
| `FarmOps.Domain` | Entities with invariants (`Farm`, `ProductionUnit`, `ProductionCycle`, `Expense`, `Sale`, `User`, `Tenant`), enums, `Money`, and the pure **allocation engine**. No dependencies. |
| `FarmOps.Application` | Use cases (`AuthService`, `FarmService`, `CycleService`, `ExpenseService`, `SaleService`, `ReportService`, `AiService`), DTOs, and the abstractions they need (`IAppDbContext`, `ICurrentUser`, `IExpenseExtractor`, `ITokenService`, ...). Expected failures return `Result<T>`, never exceptions. |
| `FarmOps.Infrastructure` | EF Core (`AppDbContext`, configurations, migration), JWT and password hashing, AI extractors, demo seeder. |
| `FarmOps.Api` | Thin controllers, authorization policies, rate limiting, CORS, security headers, error handling, Swagger. |
| `FarmOps.Tests` | Unit tests and `WebApplicationFactory` integration tests. |

## The core idea: record once, allocate on read

An expense is stored once with a **scope** (whole farm, one enterprise, one unit, or one cycle), an optional **coverage period**, and an allocation **method**. Nothing is split when it is saved. Reports ask the `AllocationEngine` to split it, so changing a rule or adding a cycle later changes reports without rewriting history.

Rules, per day of the coverage window:

1. Find the cycles eligible that day. Scope `Cycle` always charges its cycle. `Unit` uses active cycles in the unit. `Enterprise` uses active cycles of that type on the farm. `Farm` uses all active cycles on the farm.
2. Each day carries `amount / days`. The day's share is divided by the method: `Equal`, `HeadCount` or `Area`. A missing weight falls back to equal shares so a cycle without a head count is not silently dropped.
3. Days with no eligible cycle are **idle overhead**, shown separately instead of being pushed onto an unrelated cycle.

Money is integer minor units (paisa) inside the engine. `LargestRemainder` uses exact big-integer arithmetic with a deterministic tie-break, so every expense sums exactly and the same input always yields the same split. A seeded property test checks this over hundreds of random farms.

Only `Operating` expenses reach profit. `Capital` and `NonFarm` spending is reported separately as "not counted in profit". Expenses are **append-only**: a correction is a new row with a signed delta (`AdjustsId`), so the audit trail is never edited. Client-generated ids make retries idempotent; a collision with another tenant's id returns 409 without leaking anything.

## Daily operations and projected profit

`GET /reports/daily-operations` answers "what does it cost to run the farm today, and how is each cycle going". It reuses the allocation engine for a single day, so the day's cost always agrees with the P&L.

The projection is deliberately simple and explainable (`CycleOutlook`):

```
projected cost    = cost so far + recent daily running cost x days left until the expected end
projected revenue = max(expected sales, sales so far)
projected profit  = projected revenue - projected cost
```

- The owner supplies an **expected end date** and **expected total sales** per cycle. Without both, the status is `NoForecast` and no number is shown, rather than a guess.
- **Recent daily running cost** is the average over the last 30 days (or since the cycle started). Stocking costs (category Seed: seed, chicks, fingerlings) are left out of the rate because they happen once at the start, but they still count in what has been spent.
- Status from the projected margin: below 0% is `AtRisk`, below 15% is `Tight`, otherwise `OnTrack`.
- Costs that are bought in lumps distort a run rate. Recording a purchase with the period it covers (for example three weeks of feed) spreads it across those days and keeps the figure steady.
- A cycle past its expected end stops accruing projected cost and is flagged so it gets closed or re-forecast.

## Daily routine, collections and buyer balances

- **Routine**: `RoutineTask` is the template (title, time slot, active flag). `RoutineCompletion` records one tick per task per farm-local day, enforced by a unique index on (tenant, task, date), so double taps and concurrent ticks are idempotent. Ticking is limited to today and yesterday so history cannot be rewritten. Retiring a task keeps its past ticks.
- **Collections**: `CollectionEntry` is a production log (eggs, milk, vegetables, other) and carries no money of its own. When the produce is handed to a buyer, the same request creates a `Sale` that reuses the entry id, so a retry cannot double count and the revenue lands in the cycle's profit and loss. Workers can create entries, but money fields in the response are null for them.
- **Partial payments**: a `Sale` stores what was paid at the time. Money paid on a later day is a `BuyerPayment`. A buyer's balance is the sum of (sale amount - paid at sale) minus the sum of later payments, matched on the buyer name ignoring case. Later payments are cash movements only and never change profit, because the revenue was already counted when the sale was recorded.
- **Visibility**: any role can tick routine jobs, record collections and record a payment. Balances, statements and routine history are finance-only (Owner, Manager).

## Bill attachments

An `ExpenseAttachment` belongs to an expense and holds the file bytes in the database (`varbinary(max)`), so one backup covers the books and their paperwork, and tenant filters apply to files like any other row. Uploads are limited to 5 MB and 5 per expense. The type is decided from the file's first bytes (JPEG, PNG, WebP, PDF), never from the name or the declared content type, and downloads are sent with `nosniff` and a locked-down content security policy. Files are served only to signed-in Owners and Managers, so the app fetches them with the bearer token instead of using plain links. The trade-off is database size: if bills grow large, move the bytes to blob storage and keep this table as the index.

## Multi-tenancy and access control

- Every business is a `Tenant`. Farm, unit, cycle, expense and sale rows carry a `TenantId` taken from the JWT, never from the request body.
- EF Core **global query filters** hide other tenants' rows. When there is no authenticated tenant the filter value is `Guid.Empty`, so a bug fails closed (nothing visible) instead of open.
- A `SaveChanges` guard throws if an added tenant-owned row has a different tenant id than the caller.
- Parent references (for example the unit of a new cycle) are looked up through the filtered sets, so referencing another tenant's id returns 404.
- Roles: **Owner** (everything, manages users), **Manager** (structure and finance), **Worker** (read structure only). Policies `CanViewFinance`, `CanManageStructure` and `CanManageUsers` guard the endpoints, and a fallback policy requires authentication everywhere else. The UI hides what a role cannot use, but the API is the authority.

SQL Server has no row-level security feature used here; isolation is enforced in the application layer and covered by cross-tenant integration tests.

## AI expense draft

`POST /ai/expense-draft` turns a sentence into a **suggestion**. It never writes to the database.

- `IExpenseExtractor` is a Strategy. `HeuristicExpenseExtractor` runs offline and understands Bangla and English, Bangla digits, category keywords, unit and cycle names (word-boundary and longest-match aware), "yesterday", and month names ("electricity for June" becomes a 1 to 30 June period). `OpenAiExpenseExtractor` uses any OpenAI-compatible endpoint with a versioned prompt (`expense-extract-v1`).
- `ResilientExpenseExtractor` is a Decorator: if the model fails, times out or returns junk, it falls back to the heuristic reader.
- The model gets only the sentence plus the caller's own farms, units, active cycles and category keys.
- `ExpenseDraftValidator` treats the output as untrusted: ids must belong to the caller's context, scope fields must be consistent, the category must be known, amounts are rounded and range-checked, dates are bounded, text is truncated, confidence is clamped, and a large amount adds a warning. The UI highlights low-confidence fields so the user reviews them.

## Dashboard charts and the profit projection

The charts are plain SVG and CSS components (no chart library). The projection is computed in the browser from the daily-operations response by `core/projection.ts`, a pure function with its own tests. It anchors on today's running profit (profit to date of the cycles running on the report date), walks the last 14 days backwards through the daily net, then moves forward day by day: each forecast cycle adds its remaining daily running cost until its expected end and its remaining expected sales on that day. The first future day at or above zero is the "time to profit". Cycles without a forecast are left out and counted in the note under the chart.

## Language (English and Bangla)

The frontend uses a small translation layer instead of a framework: the English text is the key, `translations.ts` holds the Bangla, and the `t` pipe (or `I18n.t` in code) looks it up. Anything without a Bangla entry shows in English, so a new screen works before it is translated. `{name}` placeholders are filled from parameters, and numbers go through the same formatters as money and dates (`bn-BD` gives Bangla digits). The choice lives in a signal and in `localStorage`, so the whole UI updates without a reload.

Known limits: messages written by the API (validation errors, some AI warnings with embedded numbers) stay in English unless they match a dictionary entry, and expense categories use the API's own Bangla names.

## SOLID in practice

- **Single responsibility**: controllers translate HTTP to use-case calls; services own rules; the allocation engine only splits money; `JwtTokenService` only issues tokens.
- **Open/closed**: a new allocation method is one new `WeightedAllocationStrategy`; a new AI provider is one new `IExpenseExtractor` and one registration.
- **Liskov**: every extractor returns the same `RawExpenseDraft` shape and goes through the same validator, so they are interchangeable (the decorator relies on this).
- **Interface segregation**: small interfaces (`IPasswordService`, `ITokenService`, `IClock`, `ICurrentUser`).
- **Dependency inversion**: Application defines abstractions, Infrastructure implements them.

## Design patterns

| Pattern | Where | Why |
| --- | --- | --- |
| Strategy | `IAllocationStrategy` (Equal, HeadCount, Area), `IExpenseExtractor` | Swap behaviour without touching callers |
| Template Method | `WeightedAllocationStrategy` | Head count and area differ only in the weight they read |
| Decorator | `ResilientExpenseExtractor` | Adds fallback without changing either extractor |
| Result | `Result<T>` and `Error` | Expected failures are values mapped once to HTTP |
| Unit of Work / Repository | `AppDbContext` behind `IAppDbContext` | EF Core already is both; no generic repository on top |
| Options | `JwtOptions`, `AiOptions`, `ExpenseDraftOptions` | Validated configuration |

## Data

SQL Server is the target (`InitialCreate` migration, applied at startup). Development and tests use SQLite. Ids are client-capable `Guid.CreateVersion7()`, enums are stored as strings, all foreign keys are `Restrict`, and a filtered unique index allows only one **active** cycle per unit and enterprise (a pond can hold fish and ducks together, but not two fish cycles).

## Security notes

- JWT (HS256 pinned), claims `sub`, `tenant_id`, `role`; the signing key is required and the app will not start without a 32+ character key. Passwords are hashed with PBKDF2.
- Rate limiting: per IP on auth, per user on AI. Security headers, CORS allow-list, Swagger off outside Development, HTTPS redirect and HSTS configurable.
- Trade-off: the SPA keeps the token in `localStorage` for simplicity. An httpOnly cookie plus CSRF protection would be stronger.

## Deviations from the original plan, and what is next

This is a vertical slice, not the whole plan.

| Plan | Here |
| --- | --- |
| PostgreSQL with row-level security | SQL Server (required stack) with EF filters, a save guard and tests |
| MediatR, FluentValidation | Plain services and DataAnnotations; the app is small enough that extra layers add no value yet |
| Offline PWA, sync, SignalR | Not built. Client ids on expenses and sales are the groundwork for safe offline retry |
| Persisted, month-locked allocations | Computed on read, which is exact and simple; locking can be added when closing the books matters |
| Inventory, labor, outbox | Not built |
| Bangla-first UI | English and Bangla switch on every page, with Bangla digits and dates. English is still the default and the key text |

Other trade-offs: no refresh tokens, rate limiting is per instance, and `uniqueidentifier` with UUIDv7 does not give sequential clustering on SQL Server.
