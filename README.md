# FarmOps

Farm operations and profitability for small farms. Record each expense once, and FarmOps shares it across the ponds, sheds and plots it served, then shows what every production cycle earned.

ASP.NET Core 9, EF Core and SQL Server on the backend; Angular (standalone components, signals) on the frontend; JWT authentication; Swagger/OpenAPI.

## What you can do

- **Set up**: create farms, add production units (pond, shed, herd, plot, pen) and invite a Manager or Worker.
- **Work by activity**: the menu has an Activities section with Cattle, Goats, Poultry, Fish and Vegetables. Each page lists its running cycles with spent, earned, profit so far and projected profit, and lets you start a cycle, record a sale, add an expense, set a forecast or close the cycle.
- **Daily routine for workers**: a checklist of the day's jobs with times (for example 6-8 clean the sheds, 8-9 cut grass, 10-12 prune vegetables and trees). Workers tick a job when it is done and see who did it and when. Today and yesterday can be ticked. Owners and Managers edit the routine, start from a ready-made one, and see the last 7 days of completion.
- **Collect**: a simple form for eggs (count), milk (liters), vegetables (with a name picked from earlier entries) or anything else. If the produce goes to a buyer (bepary), enter the buyer, rate and money received now. That creates the sale under the right cycle, so profit stays right. Workers can fill it in but never see money totals.
- **Buyers**: who still owes money, what they paid at sale and later, and a statement per buyer. When a buyer pays part of the bill on a later day, record it from Collect or Buyers.
- **Daily operations**: today's running cost against the 14-day average, a 14-day cost and sales chart, month-to-date profit, and a status for every running cycle (on track, thin margin, loss risk, or no forecast).
- **Record expenses once**: pick who benefits (whole farm, one enterprise, one unit, or one cycle) and optionally a period, such as a monthly electricity bill. You can attach a photo or PDF of the bill (up to 5 files of 5 MB each, optional); the files are stored in the database with the expense, and the Bills button on any expense opens, adds or removes them.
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

The Docker path and the SQL Server migration were generated and reviewed here but could not be executed in the build environment (no Docker); the automated tests and the demo run use SQLite.

## Configuration

| Setting | Purpose | Default |
| --- | --- | --- |
| `ConnectionStrings:Default` | Database connection string | SQLite file in Development, required otherwise |
| `Database:Provider` | `SqlServer` or `Sqlite` | `SqlServer` |
| `Jwt:SigningKey` | HMAC key, **32+ chars, required** (app will not start without it) | dev-only key in Development |
| `Jwt:ExpiryMinutes` | Token lifetime | 60 |
| `Ai:Provider` | `Heuristic` or `OpenAI` | `Heuristic` |
| `Ai:ApiKey` / `Ai:Model` / `Ai:BaseUrl` | OpenAI-compatible endpoint settings | `gpt-4o-mini`, OpenAI URL |
| `Ai:MaxExpenseAmount` | Drafts above this are flagged | 1,000,000 |
| `App:TimeZone` | Farm-local "today" for defaults and reports | `Asia/Dhaka` |
| `Seed:Demo` | Seed the demo business at startup | on in Development only |
| `Cors:AllowedOrigins` | Allowed browser origins (not needed behind the proxy) | `[]` |
| `RateLimiting:AuthPerMinute` / `AiPerMinute` | Rate limits | 10 / 20 |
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
| POST | `/auth/login` | public | Sign in |
| GET | `/auth/me` | any | Current user |
| GET / POST | `/users` | Owner | List team / add a Manager or Worker |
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
| POST | `/buyers/payments` | any | Record money a buyer paid later |
| GET | `/reports/farm-pnl?farmId=&from=&to=` | Owner, Manager | Farm profit, idle overhead, cost by category |
| GET | `/reports/daily-operations?farmId=&date=` | Owner, Manager | Day's running cost, 14-day series, projected profit per running cycle |
| POST | `/ai/expense-draft` | Owner, Manager | Draft an expense from a sentence (not saved, rate limited) |

## Tests

```bash
cd backend && dotnet test          # domain, allocation, AI and API integration tests (SQLite, in-process API)
cd frontend && npm test -- --watch=false
```

The allocation engine is tested against hand-calculated figures (for example 3,000 of electricity over June with fish running all month and poultry from the 16th gives 2,250 and 750), plus a seeded property test that every taka of every expense is accounted for.

## Database migrations

```bash
cd backend
dotnet tool restore
dotnet ef migrations add <Name> -p src/FarmOps.Infrastructure -s src/FarmOps.Api -o Persistence/Migrations
```
