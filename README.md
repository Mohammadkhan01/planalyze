# TaskFlow

A task manager with an AI planning assistant. ASP.NET Core 9 + EF Core + SQL Server on the backend, Angular (standalone components, signals) on the frontend.

- Register / sign in (JWT), then create, edit, filter, search and page through your tasks.
- Each task has a status, priority, due date and a subtask checklist.
- **AI assistant**: suggests a priority, a summary and steps for a draft task, or breaks an existing task down and saves the steps. Works offline out of the box (heuristic provider) and can use any OpenAI-compatible model when you add a key.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the design, SOLID/pattern mapping, security notes and trade-offs.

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
# 1. API on http://localhost:5187 (Development uses SQLite, creates taskflow.dev.db)
cd backend/src/TaskFlow.Api
dotnet run --no-launch-profile      # ASPNETCORE_ENVIRONMENT=Development

# 2. Angular on http://localhost:4281 (proxies /api to the API)
cd frontend
npm install
npm start
```

Open http://localhost:4281, create an account and add a task. Swagger UI is at http://localhost:5187/swagger (click Authorize and paste the `accessToken` from `/api/auth/login`).

## Run with SQL Server (Docker)

```bash
cp .env.example .env     # set SA_PASSWORD and JWT_SIGNING_KEY
docker compose up --build
```

The web app is on http://localhost:8281. The API applies the EF Core migrations to SQL Server on startup.

To point the API at your own SQL Server instead, set `ConnectionStrings__Default`, `Jwt__SigningKey` and leave `Database__Provider` as `SqlServer` (the default).

## Configuration

| Setting | Purpose | Default |
| --- | --- | --- |
| `ConnectionStrings:Default` | Database connection string | SQLite file in Development, required otherwise |
| `Database:Provider` | `SqlServer` or `Sqlite` | `SqlServer` |
| `Jwt:SigningKey` | HMAC key, **32+ chars, required** (app will not start without it) | dev-only key in Development |
| `Jwt:ExpiryMinutes` | Token lifetime | 60 |
| `Ai:Provider` | `Heuristic` or `OpenAI` | `Heuristic` |
| `Ai:ApiKey` / `Ai:Model` / `Ai:BaseUrl` | OpenAI-compatible endpoint settings | `gpt-4o-mini`, OpenAI URL |
| `Cors:AllowedOrigins` | Allowed browser origins (not needed behind the proxy) | `[]` |
| `RateLimiting:AuthPerMinute` / `AiPerMinute` | Rate limits | 10 / 20 |
| `Swagger:Enabled` | Serve Swagger UI | on in Development only |

Use `dotnet user-secrets` or environment variables (`Ai__ApiKey=...`) for secrets; never commit them.

To enable a real model:

```bash
Ai__Provider=OpenAI Ai__ApiKey=sk-... dotnet run --no-launch-profile
```

If the model call fails or times out, the API logs a warning and falls back to the heuristic assistant, so the feature keeps working.

## API overview

All endpoints except `/api/auth/register`, `/api/auth/login` and `/health` require `Authorization: Bearer <token>`. Errors use RFC 9457 problem details.

| Method | Path | Description |
| --- | --- | --- |
| POST | `/api/auth/register` | Create an account, returns a token |
| POST | `/api/auth/login` | Sign in, returns a token |
| GET | `/api/auth/me` | Current user |
| GET | `/api/tasks?status=&priority=&search=&page=&pageSize=` | Paged, filtered list of your tasks |
| GET | `/api/tasks/stats` | Counts by status plus overdue |
| POST | `/api/tasks` | Create task |
| GET / PUT / DELETE | `/api/tasks/{id}` | Read / update / delete |
| PATCH | `/api/tasks/{id}/status` | Change status |
| POST | `/api/tasks/{id}/subtasks` | Add subtask |
| PATCH / DELETE | `/api/tasks/{id}/subtasks/{subtaskId}` | Toggle / remove subtask |
| POST | `/api/ai/analyze` | AI suggestion for a draft task (not saved) |
| POST | `/api/tasks/{id}/ai/breakdown` | AI subtasks + summary for an existing task (saved) |

## Tests

```bash
cd backend && dotnet test          # unit + integration tests (SQLite, in-process API)
cd frontend && npm test -- --watch=false
```

## Database migrations

```bash
cd backend
dotnet tool restore
dotnet ef migrations add <Name> -p src/TaskFlow.Infrastructure -s src/TaskFlow.Api -o Persistence/Migrations
```
