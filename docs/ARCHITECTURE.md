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

**Storage** is behind `IBillStorage`: the database (`varbinary(max)`, default) or a folder on disk (`Storage:Provider=Disk`). The rows in `ExpenseAttachment` are the index either way. The text below describes the rules that apply to both.

An `ExpenseAttachment` belongs to an expense and holds the file bytes in the database (`varbinary(max)`), so one backup covers the books and their paperwork, and tenant filters apply to files like any other row. Uploads are limited to 5 MB and 5 per expense. The type is decided from the file's first bytes (JPEG, PNG, WebP, PDF), never from the name or the declared content type, and downloads are sent with `nosniff` and a locked-down content security policy. Files are served only to signed-in Owners and Managers, so the app fetches them with the bearer token instead of using plain links. The trade-off is database size: if bills grow large, move the bytes to blob storage and keep this table as the index.

## Multi-tenancy and access control

- Every business is a `Tenant`. Farm, unit, cycle, expense and sale rows carry a `TenantId` taken from the JWT, never from the request body.
- EF Core **global query filters** hide other tenants' rows. When there is no authenticated tenant the filter value is `Guid.Empty`, so a bug fails closed (nothing visible) instead of open.
- A `SaveChanges` guard throws if an added tenant-owned row has a different tenant id than the caller.
- Parent references (for example the unit of a new cycle) are looked up through the filtered sets, so referencing another tenant's id returns 404.
- Roles: **Owner** (everything, manages users), **Manager** (structure and finance), **Worker** (read structure only). Policies `CanViewFinance`, `CanManageStructure` and `CanManageUsers` guard the endpoints, and a fallback policy requires authentication everywhere else. The UI hides what a role cannot use, but the API is the authority.

Isolation is enforced in the application layer and covered by cross-tenant integration tests. SQL Server row-level security is available as an opt-in second layer (see below).

## Livestock, stock and wages

- **Livestock** (`LivestockEvent`): a cycle's head count is its starting `HeadCount` plus the sum of signed event deltas (born +, died/sold/slaughtered/lost -), and a delete or event that would make it negative is refused. A Sold event with a price creates a `Sale` that reuses the event id, so revenue, the buyer's balance and the head count stay in step and a retry cannot double count.
- **Stock** (`StockItem`, `StockMovement`): the balance is the sum of movements (In, Use, Correction), never a stored number, so history can always be explained. An In with a cost books a Farm-scope `Expense` in the same transaction, so spending shows up once. Workers can record Use only, and cost fields are not returned to them.
- **Wages** (`Employee`, `AttendanceRecord`, `WagePayment`): attendance stores the day's rate at the time (Present counts 1, HalfDay 0.5), so a later pay change does not rewrite old days. Earned minus paid is what is owed. A payment books a Labor expense on its date unless the owner opts out. All of it is finance-only.

## Suppliers and the cash and bank book

- **Credit purchases**: an expense (or a stock purchase) can carry `OnCredit`, the part not yet paid. The expense keeps the full amount, so profit counts the cost on the day it was incurred, and the supplier is the expense's `Vendor`. Payments and opening balances are `SupplierEntry` rows. What is owed is credit plus opening balance minus payments, per supplier name, and a payment above that is refused.
- **Cash book**: nothing is entered twice. The book is computed on read from money that moved elsewhere (sales paid on the day, buyer payments, expenses paid now, wages, supplier payments) plus manual `AccountEntry` rows (owner money in or out, transfers, other). Anything that names no account counts as cash. The default "Cash in hand" account is created on first use and starts at the oldest money record. Each account has an opening balance and date, and a balance is never stored.

## Batch performance

`PerformanceService` reads the same cost and sales data as the P&L and adds the livestock log and stock movements. Death rate is deaths over the animals started plus received. Feed conversion is feed used (stock movements in kg for the cycle) over meat sold (kg) or weight gained when animals are tracked; if feed was recorded in other units the figure is withheld and the page says so, because a wrong ratio is worse than none. Cost per kg, egg or litre divides all cost, including the cycle's share of shared bills, by what came out.

## Animals and the Eid planner

`Animal` is the detail behind a batch's head count. Linking an animal to a batch keeps the livestock log and sales consistent: calving adds births, an exit adds a death or a sale (with the buyer's balance), and the head count never goes below zero. Weights, milk (one figure per animal, day and session) and events are append-only apart from short-window deletes by an owner or manager. The Eid plan is a straight-line estimate: daily gain is taken from the first and last weighings when they are at least 7 days apart, otherwise from the assumed gain in the request. A row counts toward the totals only when it has both an expected price (the animal's own target, or price per kg times projected weight) and a cost (purchase price plus its share of the batch cost); the rest are listed but not totalled. It is a planning aid, not a promise.

## Alerts by SMS or WhatsApp

`AlertService` already produces facts. `AlertDigestRunner` turns them into one message per person per day through `IMessageSender`, in that person's language, and records a `NotificationLog` row. The row doubles as the lock: a unique index on user and day means two servers cannot both send, a failed send is retried up to three times, and a stale pending row is retryable after 15 minutes. Nothing is sent before `DigestHour` or after `DigestLastHour` (farm-local), and a day with nothing to say is logged as skipped. Workers never receive money alerts. The Twilio sender and the background worker are only registered when `Notifications:Provider=Twilio`; without it the app behaves as before and the settings screen says messages are not switched on. Credentials come from configuration, never from the database or the browser. Delivery has been tested against a fake HTTP handler for the request shape, not against a live Twilio account.

## Alerts

`GET /alerts` returns facts, not sentences: `{ kind, severity, subject, detail, amount, days, link }`. The browser words them in the reader's language. Kinds: missed routine job, low stock, high mortality (3% in 14 days warns, 8% is critical, with at least two deaths), cycle past its end date, buyer who owes and has not paid for 7 or more days (30 is critical), wages owed beyond a week of pay, a supplier you owe and have not paid for 30 days (60 is critical), a cow due to calve within 14 days, and animals not weighed for over 30 days. Finance-only kinds are filtered out for Workers on the server.

## Buyers, names and exports

Buyer identity is still the typed name, which keeps entry fast on a phone. `BuyerNames.Key` removes titles (bepary, vai, mia, haji, md...) and case; two names look alike when their keys are equal, one is a prefix of the other (4+ letters), or they differ by one letter (5+ letters). Duplicates are grouped and offered to the owner, and merging rewrites the name on sales and payments after confirmation. It never merges on its own.

Exports are CSV with a byte-order mark so Excel opens Bangla correctly. Cells that start with `=`, `+`, `-`, `@` or a control character are prefixed with `'` so a spreadsheet cannot run them as formulas. Exports are finance-only and capped at 50,000 rows. PDF is the browser's print dialog on the statement pages.

## Offline use and the installed app

- A service worker (`ngsw-config.json`) caches the app shell, and caches API reads with a network-first strategy and a short timeout, so a farm with weak signal sees the last data it loaded. The cache is deleted at sign-out.
- Writes that are safe to repeat go through `OfflineQueue`: a POST that carries a client-made id, or a PUT that sets a state (a routine tick, an attendance mark). On a network failure the request is stored in `localStorage` under the user's id and the screen shows the change as done. It is sent when the browser reports it is online, every 30 seconds, and on demand. A 4xx answer moves it to a visible "not accepted" list; 5xx, 401, 408 and 429 are retried. Entries are keyed so the same entry or the same worker-and-day is held once.
- The access token stays in memory and the refresh token is an HttpOnly cookie. If the app starts with no connection it continues from a cached profile (an offline session with no token) and refreshes when the network returns. A sign-out made offline finishes on the server once online.
- Not queued, on purpose: anything that edits money in ways that depend on the current server state (expenses, setup, deletes).

## Face and fingerprint sign-in (passkeys)

Sign-in with the phone's own face, fingerprint or screen lock uses WebAuthn passkeys, not a face-matching model of our own. A browser-side face check would be easy to fool and would mean storing biometric data; with a passkey the phone does the recognising and the server holds only a public key.

- **Setup** needs a signed-in person. The server issues a one-time challenge (`PasskeyChallenge`, stored with a 5-minute life and deleted the moment it is used, even if the answer is wrong, so a recorded answer cannot be replayed). The device creates a key pair that requires user verification and is discoverable, so the login screen needs no email. Up to 5 devices per person.
- **Sign-in** is anonymous and rate limited like the other auth routes. The server checks the challenge, the origin, the domain hash, that the face or fingerprint check really happened, the signature, and that the counter moves forward when the device keeps one. The answer then goes through the same `AuthController.Answer` as a password sign-in, so the refresh cookie and rotation are identical. A locked account stays locked.
- **Where the code is**: the use case (`PasskeyService`) sits in Application and talks to `IPasskeyProtocol`, which `Fido2PasskeyProtocol` in Infrastructure implements with the Fido2 library. Everything crosses that boundary as the JSON a browser produces, so the use case has no library types. `PasskeyCredential` and `PasskeyChallenge` are not tenant-owned, like `RefreshToken`, because they are read before a tenant is known.
- **Revocation**: a person removes their own devices; the owner can remove all of a worker's (which also signs them out), and an owner password reset does the same, because a reset usually means a lost phone.
- **Configuration**: a passkey is bound to the domain it was made on, so `Passkeys:RelyingPartyId` and `Passkeys:Origins` must be set to the real address, and changing the domain later invalidates every device. With them empty the feature is off and the button does not appear.
- **Tests**: a software authenticator in the test project (`TestAuthenticator`) produces genuine WebAuthn registration and sign-in data, so the checks above run for real: replay, wrong site, wrong key, no user verification, an unknown device and a counter that goes backwards are all refused. The browser flow was also run end to end in Chrome with a virtual authenticator. It has not been tried on a physical phone's face unlock.
- **Not covered**: the Android app. A WebAuthn passkey is tied to a web domain, which a WebView on `https://localhost` does not have, so the app would need its own biometric prompt over a stored device token. That is a separate piece of work.

## Bill reading (OCR)

`tesseract.js` runs in the browser, loaded only when the button is used; the language data (English about 11 MB) is served from `/ocr/` with a long cache and is not part of the first load. `parseReceipt` picks the total (keywords such as "Grand total" or "মোট", otherwise the largest sensible number, skipping subtotal, VAT and phone numbers), a date (several formats, Bangla digits, never in the future) and the vendor line. The result only pre-fills the form, and fields it filled are highlighted until the user edits them. It reads clean, printed test receipts in English and Bangla correctly in a real browser; accuracy on crumpled, tilted, low-light or handwritten receipts has not been measured.

## Row-level security (optional, SQL Server)

`Database:RowLevelSecurity=true` makes the app also enforce tenant isolation inside the database. The script is generated from the EF model (`docs/sql/row-level-security.sql`): one `security.fn_tenant_access` function and a `TenantPolicy` with a FILTER and a BLOCK predicate on every tenant-owned table. A connection interceptor sets `SESSION_CONTEXT` to the caller's tenant, or to a bypass flag when there is no tenant (sign-in, refresh and startup, which must look across tenants). This is defense in depth against a missing query filter, not a replacement for the application checks, and those unauthenticated paths run with the bypass. It has not been executed against a real server by the author; the CI job for it is marked as allowed to fail until it has been seen green.

## Operations

Health checks (`/health/live`, `/health/ready`), request logging with a request id (no query string, no body), and the time zone clock (`IClock.Today` and `LocalNow` use `App:TimeZone`, so a server in UTC still has the right "today"). A test compares the EF model with the migrations so a model change without a migration fails the build.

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

Messages written by the API are translated in the browser: static ones by exact text, and ones with numbers or names filled in ("Only 5 are recorded...") by matching them against the translated templates and putting the values back, with digits localised. `npm run i18n:check` scans the templates, the code and the backend's message list, and fails the build if any has no Bangla. A new backend message must be added to `frontend/scripts/backend-errors.txt` and to `translations.ts`. Expense categories use the API's own Bangla names.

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
- Access tokens live in memory only; the refresh token is an HttpOnly, SameSite cookie, stored hashed on the server and rotated on every use, with reuse detected. Five wrong passwords lock an account for 15 minutes, and the sign-in message does not say whether the email exists. Owners can issue a temporary password that must be changed at first sign-in.
- Uploaded bills are typed from their bytes, and CSV cells are escaped against formula injection.

## Deviations from the original plan, and what is still open

| Plan | Here |
| --- | --- |
| PostgreSQL with row-level security | SQL Server (required stack) with EF filters, a save guard and tests, plus an opt-in database-level RLS script that is unverified on a real server |
| MediatR, FluentValidation | Plain services and DataAnnotations; the app is small enough that extra layers add no value yet |
| Offline PWA, sync | Built for the daily entries (see above); expenses and setup need a connection. No SignalR or live push |
| Persisted, month-locked allocations | Computed on read, which is exact and simple; locking can be added when closing the books matters |
| Inventory, labor | Built (stock and wages). No outbox |
| Bangla-first UI | English and Bangla switch on every page, with Bangla digits and dates, checked by `i18n:check`. English is still the default and the key text |

Still open, and worth knowing before relying on it:

- The whole test suite (migrations and row-level security included) has been run against SQL Server 2022 in Docker; the CI workflow is written to do the same and has not been seen to run on a real runner.
- SMS and WhatsApp delivery has not been tried against a live Twilio account.
- OCR accuracy on real-world receipts (crumpled, tilted, handwritten) is unmeasured.
- Offline behaviour is covered by unit tests and was exercised in a real browser with a production build (cold start offline, queued tick sent on reconnect), but it is not an automated test in the repository.
- Buyers are still identified by typed name (with duplicate detection), not by an id.
- Backups, monitoring and alerting are the host's job; the app offers health checks and request logs only.
- Rate limiting is per instance, and `uniqueidentifier` with UUIDv7 does not give sequential clustering on SQL Server.
