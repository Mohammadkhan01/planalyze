# FarmOps

Farm operations and profitability for small farms. Record each expense once, and FarmOps shares it across the ponds, sheds and plots it served, then shows what every production cycle earned.

ASP.NET Core 9, EF Core and SQL Server on the backend; Angular (standalone components, signals) on the frontend; JWT access tokens with rotating refresh cookies; Swagger/OpenAPI. The app installs on a phone (PWA) and keeps working without a connection.

## What you can do

- **Set up**: create farms, add production units (pond, shed, herd, plot, pen) and invite a Manager or Worker.
- **Work by activity**: the menu has an Activities section with Cattle, Goats, Poultry, Fish and Vegetables. Each page lists its running cycles with spent, earned, profit so far and projected profit, and lets you start a cycle, record a sale, add an expense, set a forecast or close the cycle.
- **Daily routine for workers**: a checklist of the day's jobs with times (for example 6-8 clean the sheds, 8-9 cut grass, 10-12 prune vegetables and trees). Workers tick a job when it is done and see who did it and when. Today and yesterday can be ticked. Owners and Managers edit the routine, start from a ready-made one, and see the last 7 days of completion.
- **Collect**: a simple form for eggs (count), milk (liters), vegetables (with a name picked from earlier entries) or anything else. If the produce goes to a buyer (bepary), enter the buyer, rate and money received now. That creates the sale under the right cycle, so profit stays right. Workers can fill it in but never see money totals.
- **Buyers**: who still owes money, what they paid at sale and later, and a statement per buyer. When a buyer pays part of the bill on a later day, record it from Collect or Buyers.
- **Daily operations**: today's running cost against the 14-day average, a 14-day cost and sales chart, month-to-date profit, and a status for every running cycle (on track, thin margin, loss risk, or no forecast).
- **Record expenses once**: pick who benefits (whole farm, one enterprise, one unit, or one cycle) and optionally a period, such as a monthly electricity bill. You can attach a photo or PDF of the bill (up to 5 files of 5 MB each, optional); the files are stored with the expense (in the database by default, or on disk with `Storage:Provider=Disk`), and the Bills button on any expense opens, adds or removes them. **Read amount and date** reads a bill photo on the phone (English and Bangla) and fills the form; you check it before saving.
- **Livestock**: births, deaths, sales, slaughter and losses for cattle, goats, poultry and fish. The head count of a cycle is its starting count plus these events, never below zero. A sale with a price becomes a sale under the cycle and adds to what the buyer owes.
- **Stock**: feed, medicine and supplies. Record what you buy (with its cost, which becomes a farm expense) and what you use (optionally for one cycle), and see what is left and what is running low. Workers can record use but never see costs.
- **Wages**: workers and their daily pay, a daily attendance sheet (present, half day, absent), what each has earned and been paid, and a printable statement. Paying wages adds a Labor expense on the payment date. Owners and Managers only.
- **Needs attention**: on the dashboard and the daily routine, a short list of what needs a look today: a missed routine job, stock running low, unusual deaths, a cycle past its end date, a buyer who owes money and has gone quiet, and wages owed. Workers see only the routine and stock items.
- **Batch performance**: for every batch, the death rate, feed conversion (kg of feed per kg of meat), and what each kg, egg or litre cost you, all costs included, next to what it sold for. Feed counts only when it was recorded in kg, and the page says so when some was not.
- **Suppliers and the cash and bank book**: record an expense or stock purchase with the part still unpaid and the supplier shows what you owe, with a statement and a place to record payments (and money you owed before using the app). The cash book shows cash, bank and bKash/Nagad accounts, builds itself from sales, expenses, wages and payments, and lets you add owner money in or out and transfers between accounts.
- **Animals**: a record for each cow and goat with breed, parents (in the herd or typed in), weight log with a chart, milk per cow, breeding and calving (calves join the herd linked to their mother), and sold or died. A milk sheet takes the litres of every cow for one milking in one go.
- **Eid sale planner**: for fattening animals, projects the weight at the sale date from each animal's own weighings (or an assumed gain), then the expected price, cost so far and profit. Animals without a price or cost are left out of the totals and the page says how many.
- **Alerts on the phone**: a short morning summary by SMS or WhatsApp, so nobody has to open the app. Each person sets their own number and language (an owner can set it for the team). Workers never get money alerts. Off until a provider is configured (see Configuration).
- **Face or fingerprint sign-in**: on My account, a person sets up their phone once; after that the login screen has a button that asks the phone to check their face or fingerprint (their screen lock if the phone has neither), with no email or password to type. It is built for workers. The phone does the recognising and FarmOps only keeps a public key, so no photo or face data is stored. The owner can cut off a worker's phones from Setup, and resetting a worker's password does the same. Off until the server is told its web address (see Configuration). Works in the browser and the installed web app; the Android project does not offer it yet.
- **Exports and printing**: CSV downloads for expenses, sales, collections, buyers (with a statement per buyer), stock and wages; buyer and wage statements print (save as PDF from the browser's print dialog).
- **Similar buyer names**: Buyers shows names that look like the same person ("Rahim", "Rahim Bepary", "Haji Rahim") and combines them into one account when you confirm.
- **Works offline**: ticks, collections, buyer payments, livestock events, stock entries and attendance made without a connection are kept on the phone and sent when it is back, once each. A banner shows what is waiting and what the server turned down.
- **See profit**: a dashboard with charts (profit and loss by cycle, spending by category, and a projection of when the running cycles reach profit), with profit and cost for each activity separately, a cycle P&L (revenue, direct cost, shared cost, margin, cost per head, cost by category) and a farm P&L with idle overhead. "How was this split?" explains any expense line by line.
- **English or Bangla**: a language switch in the header of every page (and at the bottom of the left menu) changes every label, button and message, plus digits and dates, and remembers the choice in the browser.
- **AI expense draft**: type or dictate a sentence in Bangla or English (`আজ পুকুর ২ এর বেড়া মেরামতে ৪৫০০ টাকা দিলাম`) and the form is pre-filled. Nothing is saved until you press Save.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the design, how shared costs are allocated, tenant isolation, SOLID/pattern mapping, and the trade-offs taken.

## Repository layout

```
backend/    ASP.NET Core solution (Domain, Application, Infrastructure, Api, Tests)
frontend/   Angular app
docs/       Architecture and design notes
docker-compose.yml   SQL Server + API + web
```

## Run locally (no database install needed)

Prerequisites: .NET 9 SDK, Node 20+.

```bash
# 1. API on http://localhost:5187 (Development uses SQLite and seeds demo data)
cd backend/src/FarmOps.Api
dotnet run --no-launch-profile      # ASPNETCORE_ENVIRONMENT=Development

# 2. Angular on http://localhost:4281 (proxies /api to the API)
cd frontend
npm install
npm start
```

Open http://localhost:4281 and sign in with the demo owner:

| Role | Email | Password |
| --- | --- | --- |
| Owner | `demo@farmops.local` | `Demo-pass-123` |
| Manager | `manager@farmops.local` | `Demo-pass-123` |
| Worker | `worker@farmops.local` | `Demo-pass-123` |

The demo business, "Huzaif & Manha Farm", is a mixed farm with dairy cows, goats, broilers (one running and one closed batch), a fish pond and two vegetable plots, with about two months of expenses and sales. The worker sees structure only, with no money screens. You can also register a fresh business from the sign-up page.

Swagger UI is at http://localhost:5187/swagger (click Authorize and paste the `accessToken` from `/api/v1/auth/login`). Demo data is only seeded when `Seed:Demo=true` (on in Development, off otherwise).

## Run with SQL Server (Docker)

```bash
cp .env.example .env     # set SA_PASSWORD and JWT_SIGNING_KEY
docker compose up --build
```

The web app is on http://localhost:8281. The API applies the EF Core migration to SQL Server on startup. To use your own SQL Server, set `ConnectionStrings__Default` and `Jwt__SigningKey` and leave `Database__Provider` as `SqlServer` (the default).

**Honest status:** the Docker path, the SQL Server migrations and the optional row-level security script have never been run by the author, because the build environment had no Docker. The automated tests and the demo use SQLite. The CI workflow (`.github/workflows/ci.yml`) runs the whole backend suite against a real SQL Server container, through the real migrations, so the first push to a repository with Actions enabled will show whether that path is healthy. A test also fails whenever the model changes without a matching migration.

## Configuration

| Setting | Purpose | Default |
| --- | --- | --- |
| `ConnectionStrings:Default` | Database connection string | SQLite file in Development, required otherwise |
| `Database:Provider` | `SqlServer` or `Sqlite` | `SqlServer` |
| `Jwt:SigningKey` | HMAC key, **32+ chars, required** (app will not start without it) | dev-only key in Development |
| `Jwt:ExpiryMinutes` | Access token lifetime | 60 |
| `Jwt:RefreshDays` | Refresh cookie lifetime (rotating, HttpOnly) | 30 |
| `Storage:Provider` / `Storage:Path` | Where bill files go: `Database` (default) or `Disk` with a folder | `Database` |
| `Database:RowLevelSecurity` | SQL Server only: also enforce tenant isolation inside the database (see ARCHITECTURE.md) | off |
| `Ai:Provider` | `Heuristic` or `OpenAI` | `Heuristic` |
| `Ai:ApiKey` / `Ai:Model` / `Ai:BaseUrl` | OpenAI-compatible endpoint settings | `gpt-4o-mini`, OpenAI URL |
| `Ai:MaxExpenseAmount` | Drafts above this are flagged | 1,000,000 |
| `App:TimeZone` | Farm-local "today" for defaults and reports | `Asia/Dhaka` |
| `Seed:Demo` | Seed the demo business at startup | on in Development only |
| `Cors:AllowedOrigins` | Allowed browser origins (not needed behind the proxy) | `[]` |
| `RateLimiting:AuthPerMinute` / `AiPerMinute` | Rate limits | 10 / 20 |
| `Notifications:Provider` | `None` (nothing is sent) or `Twilio` (SMS and WhatsApp) | `None` |
| `Notifications:Twilio:AccountSid` / `AuthToken` / `FromSms` / `FromWhatsApp` | Twilio credentials and sender numbers. Set them as environment variables on the server, never in the repository | empty |
| `Notifications:DigestHour` / `DigestLastHour` | Farm-local hours between which the morning summary is sent (a summary that cannot be sent by the last hour is dropped for the day) | 7 / 21 |
| `Notifications:DefaultCountryCode` | Added to numbers typed with a leading zero | `+880` |
| `Passkeys:RelyingPartyId` / `Origins` | Switches on face and fingerprint sign-in. `RelyingPartyId` is the domain people sign in from (for example `farm.example.com`, no `https://`); `Origins` lists the full web addresses (`https://farm.example.com`). A device set up on one domain does not work on another | off in production, `localhost` in Development |
| `Swagger:Enabled` | Serve Swagger UI | on in Development only |

Use `dotnet user-secrets` or environment variables (`Ai__ApiKey=...`) for secrets; never commit them. To enable a real model:

```bash
Ai__Provider=OpenAI Ai__ApiKey=sk-... dotnet run --no-launch-profile
```

The model only ever sees the sentence and the caller's own farms, units, active cycles and category names. Its output is validated like any other untrusted input. If the call fails or times out, the API logs a warning and falls back to the built-in Bangla/English reader, so the feature keeps working without a key.

## API overview

All routes are under `/api/v1`. Everything except `auth/register`, `auth/login` and `/health` requires `Authorization: Bearer <token>`. Errors are RFC 9457 problem details (400 validation, 401, 403, 404, 409 conflict, 422 business rule).

| Method | Path | Roles | Description |
| --- | --- | --- | --- |
| POST | `/auth/register` | public | Create a business and its Owner |
| POST | `/auth/login` | public | Sign in (five wrong passwords lock the account for 15 minutes) |
| POST | `/auth/refresh`, `/auth/logout` | cookie | Rotate the refresh cookie / end the session |
| POST | `/auth/change-password` | any | Change your own password (also required after a reset) |
| GET | `/auth/me` | any | Current user |
| GET | `/auth/passkeys/status` | public | Whether face and fingerprint sign-in is switched on |
| POST | `/auth/passkeys/login/options`, `/auth/passkeys/login` | public | Sign in with a face or fingerprint (one-time challenge, then the device's signed answer) |
| POST | `/auth/passkeys/register/options`, `/auth/passkeys/register` | any | Set up the device in your hand |
| GET / DELETE | `/auth/passkeys`, `/auth/passkeys/{id}` | any | List or remove your own devices |
| DELETE | `/users/{id}/passkeys` | Owner | Remove every face or fingerprint device of a team member and sign them out |
| GET / POST | `/users` | Owner | List team / add a Manager or Worker |
| POST | `/users/{id}/reset-password` | Owner | Set a temporary password the person must change |
| GET / POST / PUT | `/farms` | read: any, write: Owner, Manager | Farms |
| GET / POST / PUT | `/units` | read: any, write: Owner, Manager | Ponds, sheds, plots |
| POST | `/units/{id}/archive` | Owner, Manager | Archive (blocked while a cycle is active) |
| GET / POST | `/cycles` | read: any, write: Owner, Manager | List / start a cycle |
| POST | `/cycles/{id}/close` | Owner, Manager | Close a cycle |
| PUT | `/cycles/{id}/forecast` | Owner, Manager | Set expected end date and expected sales |
| GET | `/cycles/{id}/pnl` | Owner, Manager | Cycle profit and loss |
| GET / POST | `/expenses` | Owner, Manager | Paged register / record an expense (client `id` makes retries safe) |
| POST | `/expenses/{id}/adjust` | Owner, Manager | Append a signed correction |
| GET | `/expenses/{id}/allocation` | Owner, Manager | How the expense was split |
| GET / POST | `/expenses/{id}/attachments` | Owner, Manager | List / attach a bill (multipart `file`; JPEG, PNG, WebP or PDF, 5 MB, 5 per expense) |
| GET / DELETE | `/expense-attachments/{id}` | Owner, Manager | Download / remove one bill file |
| GET | `/expense-categories` | any | Categories in English and Bangla |
| GET / POST | `/sales` | Owner, Manager | Sales |
| GET / POST / PUT / DELETE | `/routine/tasks` | read: any, write: Owner, Manager | Daily routine jobs; `POST /routine/tasks/starter` adds a ready-made routine |
| GET | `/routine/day?farmId=&date=` | any | The day's checklist with done status |
| PUT | `/routine/tasks/{id}/completions/{date}` | any | Tick or untick a job (today or yesterday only) |
| GET | `/routine/history?farmId=&days=` | Owner, Manager | Completion per day |
| GET / POST | `/collections` | any (money fields hidden from Workers) | Eggs, milk, vegetables; an optional buyer creates a sale |
| GET | `/collections/suggestions?farmId=` | any | Buyer names, last rates and vegetable names |
| GET | `/buyers`, `/buyers/statement` | Owner, Manager | Balance owed per buyer and a statement |
| GET / POST | `/buyers/duplicates`, `/buyers/merge` | Owner, Manager | Names that look alike / combine two names |
| POST | `/buyers/payments` | any | Record money a buyer paid later |
| GET | `/reports/farm-pnl?farmId=&from=&to=` | Owner, Manager | Farm profit, idle overhead, cost by category |
| GET | `/reports/daily-operations?farmId=&date=` | Owner, Manager | Day's running cost, 14-day series, projected profit per running cycle |
| GET / POST / DELETE | `/livestock/events`, `/livestock/summary` | read: any, write: any (delete: Owner, Manager) | Births, deaths, sales and head count |
| GET / POST / PUT / DELETE | `/stock/items`, `/stock/movements` | any (costs and item setup: Owner, Manager) | Stock items and what came in, went out or was corrected |
| GET / POST / PUT / DELETE | `/wages/employees`, `/wages/attendance`, `/wages/payments`, `/wages/employees/{id}/statement` | Owner, Manager | Workers, attendance, wage payments |
| GET | `/reports/batch-performance?farmId=` | Owner, Manager | Death rate, feed conversion and cost per kg, egg or litre for every batch |
| GET / POST | `/suppliers`, `/suppliers/statement`, `/suppliers/payments`, `/suppliers/opening` | Owner, Manager | What you owe each supplier, statement, payments and opening balances |
| GET / POST / PUT / DELETE | `/cashbook`, `/cashbook/accounts`, `/cashbook/entries` | Owner, Manager | Cash and bank book, accounts, owner money in or out and transfers |
| GET / POST / PUT | `/animals`, `/animals/{id}` | read and create: any, edit: Owner, Manager | Animal records |
| POST / DELETE | `/animals/{id}/weights`, `/animals/weights/{id}` | any (delete: Owner, Manager, last 7 days) | Weight log |
| POST / GET | `/animals/{id}/milk`, `/animals/milk-batch`, `/animals/milk-sheet` | any | Milk per cow and the milk sheet |
| POST | `/animals/{id}/events`, `/animals/{id}/exit` | any (prices: Owner, Manager) | Breeding, calving and notes; sold or died |
| GET | `/animals/eid-plan?farmId=&targetDate=&pricePerKg=&dailyGainKg=&wantedKg=` | Owner, Manager | Eid sale planner |
| GET / PUT / POST | `/notifications/settings`, `/notifications/test` | any | Your phone, channel and language; send yourself a test |
| PUT | `/users/{id}/notifications` | Owner | Set a team member's phone, channel and language |
| GET | `/alerts?farmId=` | any (finance items hidden from Workers) | What needs attention today |
| GET | `/exports/{expenses,sales,collections,buyers,buyers/statement,stock,wages}` | Owner, Manager | CSV downloads |
| GET | `/health`, `/health/live`, `/health/ready` | public | Liveness, and readiness with a database check |
| POST | `/ai/expense-draft` | Owner, Manager | Draft an expense from a sentence (not saved, rate limited) |

## Tests

```bash
cd backend && dotnet test          # domain, allocation, AI and API integration tests (SQLite, in-process API)
cd frontend && npm test -- --watch=false
cd frontend && npm run i18n:check  # fails when any screen text or server message has no Bangla
```

To run the backend suite against SQL Server, through the real migrations (each test class gets a throwaway database):

```bash
FARMOPS_TEST_SQLSERVER="Server=localhost,1433;User Id=sa;Password=...;TrustServerCertificate=True" dotnet test
FARMOPS_TEST_RLS=1 ...             # the same, with row-level security switched on
```

Tests pin the farm's time zone (Asia/Dhaka) rather than assuming the machine's, so they pass on a UTC build agent at any hour.

## Operations

- `/health/live` answers as soon as the process is up; `/health/ready` also checks the database. Point the load balancer at `ready`.
- Every request is logged with method, path, status, duration and user id (never the query string or body), and carries an `X-Request-Id` header you can quote when something goes wrong.
- Back up the database (and the bills folder when `Storage:Provider=Disk`) with your host's tooling; nothing in the app does it for you. Restore by pointing the app at the restored database; migrations are applied at startup.

The allocation engine is tested against hand-calculated figures (for example 3,000 of electricity over June with fish running all month and poultry from the 16th gives 2,250 and 750), plus a seeded property test that every taka of every expense is accounted for.

## Database migrations

```bash
cd backend
dotnet tool restore
dotnet ef migrations add <Name> -p src/FarmOps.Infrastructure -s src/FarmOps.Api -o Persistence/Migrations
```
