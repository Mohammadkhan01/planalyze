# Architecture

TaskFlow is a task manager with an AI planning assistant. The backend follows Clean Architecture; dependencies only point inwards.

```
Api  ──►  Application  ◄──  Infrastructure
              │
              ▼
           Domain
```

| Project | Responsibility |
| --- | --- |
| `TaskFlow.Domain` | Entities with behaviour and invariants (`TaskItem`, `Subtask`, `User`), enums. No dependencies. |
| `TaskFlow.Application` | Use cases (`AuthService`, `TaskService`, `AiService`), DTOs, and the interfaces the use cases need (`ITaskRepository`, `ITaskAssistant`, `ITokenService`, ...). Returns `Result<T>`, never throws for expected failures. |
| `TaskFlow.Infrastructure` | EF Core (`AppDbContext`, configurations, migrations, repositories), JWT + password hashing, AI providers. |
| `TaskFlow.Api` | Thin controllers, auth/rate-limit/CORS/Swagger wiring, error handling. |
| `TaskFlow.Tests` | Unit tests and `WebApplicationFactory` integration tests. |

## SOLID in practice

- **Single responsibility**: controllers only translate HTTP to use-case calls; services own business rules; repositories own queries; `JwtTokenService` only issues tokens.
- **Open/closed**: a new AI provider is a new `ITaskAssistant` plus one line of registration. No service changes.
- **Liskov**: every `ITaskAssistant` returns the same validated `AssistantSuggestion` shape, so they are interchangeable (the decorator relies on this).
- **Interface segregation**: small, role-specific interfaces (`IPasswordService`, `ITokenService`, `IClock`, `ICurrentUser`) instead of one large "security" or "context" interface.
- **Dependency inversion**: Application defines the abstractions, Infrastructure implements them. `AppDbContext` is exposed to Application only as `IUnitOfWork`.

## Design patterns

| Pattern | Where | Why |
| --- | --- | --- |
| Strategy | `ITaskAssistant`: `HeuristicTaskAssistant`, `OpenAiTaskAssistant` | Swap AI backends by configuration. |
| Decorator | `ResilientTaskAssistant` | Adds "fall back to the offline assistant if the LLM fails or times out" without touching either provider. |
| Repository + Unit of Work | `ITaskRepository`, `IUserRepository`, `IUnitOfWork` | Keeps EF Core out of the use cases and makes them testable. |
| Result | `Result<T>`, `Error` | Expected failures (not found, conflict, ...) are values; `ResultExtensions` maps them to RFC 9457 problem details in one place. |
| Factory (DI) | `AddAiAssistant` | Chooses the provider chain from `Ai:*` options. |
| Options | `JwtOptions`, `AiOptions` | Validated at startup (`ValidateOnStart`), so misconfiguration fails fast. |
| Aggregate | `TaskItem` owns `Subtask`s | All subtask changes go through the aggregate root. |

## Security

- **Authentication**: JWT bearer (HS256, algorithm pinned, issuer/audience/lifetime validated, 30 s skew). A fallback authorization policy requires an authenticated user on every endpoint unless explicitly `[AllowAnonymous]`.
- **Authorization**: every task query is scoped by `OwnerId` in the repository. Another user's task id returns `404`, which does not reveal that it exists.
- **Passwords**: ASP.NET Core Identity's PBKDF2 hasher (per-user salt, versioned). Login does a hash verification even for unknown emails and returns one generic message, to limit user enumeration and timing differences.
- **Secrets**: the signing key is never committed. `appsettings.json` leaves it empty and startup validation fails if it is missing or shorter than 32 chars. Development uses a clearly labelled dev-only key.
- **Input validation**: DataAnnotations on every request DTO, string length limits matching the DB columns, enum range validation, page size capped at 100.
- **SQL injection**: EF Core parameterised queries only.
- **Abuse protection**: fixed-window rate limits (login/register per IP, AI per user), because the AI endpoint costs money.
- **Hardening**: security headers (`nosniff`, `X-Frame-Options`, CSP `default-src 'none'` for API responses, `no-store`), HSTS + HTTPS redirect outside Development, restrictive CORS (explicit origin list), Swagger disabled by default outside Development, generic 500 responses with a trace id and no stack traces.
- **AI-specific**: task text is untrusted. It is sent to the model as JSON data (not concatenated into instructions), the reply is parsed strictly and every field is clamped/validated (length, priority enum, max 8 subtasks) before use; an invalid reply triggers the fallback.

Known trade-offs (reasonable next steps): the token is stored in `localStorage` (simple, but exposed to XSS; an HttpOnly cookie + CSRF protection or a BFF would be stronger), there are no refresh tokens or token revocation, and the rate limiter is per instance (use a distributed limiter behind a load balancer).

## AI feature

Two entry points, one abstraction (`ITaskAssistant`):

1. `POST /api/ai/analyze`: given a draft title/description/due date, returns a summary, suggested priority and subtasks. Nothing is saved. The Angular task dialog uses it so the user can review and apply suggestions.
2. `POST /api/tasks/{id}/ai/breakdown`: generates subtasks and a summary for an existing task and persists them. Idempotent: subtasks that already exist (case-insensitive) are skipped, and a task is capped at 25 subtasks.

Providers:

- `Heuristic` (default): deterministic and offline. Detects urgency from keywords and due-date proximity, reuses bullet/numbered lines from the description as subtasks, and otherwise generates a generic plan. No API key needed.
- `OpenAI`: any OpenAI-compatible `chat/completions` endpoint (`Ai:BaseUrl`, `Ai:Model`, `Ai:ApiKey`) using JSON mode. Wrapped in the resilient decorator with a request timeout.

## Data model

```
Users 1 ──< Tasks 1 ──< Subtasks
```

Enums are stored as strings for readable data. Ids are client-generated GUIDs (`ValueGeneratedNever`) so that subtasks added to a tracked aggregate are inserted rather than treated as updates. Indexes: unique `Users.Email`, `(OwnerId, Status)` and `(OwnerId, DueDateUtc)` on tasks.

SQL Server is the target database (migrations live in `TaskFlow.Infrastructure/Persistence/Migrations` and run at startup). For zero-install local development the `Development` profile uses SQLite via `Database:Provider=Sqlite` and `EnsureCreated`; the same code and queries run on both providers.

## Frontend

Angular with standalone components only, signals for state, lazy-loaded routes, functional guards and interceptor, typed reactive forms.

- `core/`: models, `AuthService` (session in signals + `localStorage`, expiry checked on load), `authInterceptor` (adds the bearer token to `/api/*` only, signs out on 401 from protected calls), guards, `TaskApiService`.
- `features/auth`: one page component for login and registration.
- `features/tasks`: dashboard (`TasksPage`), `TaskCard` (inline status, subtasks, AI breakdown), `TaskEditor` (native `<dialog>` with AI suggestions).
- Responsive layout (grid collapses at 700 px / 560 px), light and dark themes via `prefers-color-scheme`, labelled controls, focus styles, `aria-live` regions, reduced-motion support.
- Loading skeletons, empty states, filtered-empty state, and error states with retry.
- The dev server proxies `/api` to the backend (`proxy.conf.json`), and nginx does the same in Docker, so the browser only talks to one origin and CORS is not needed in either setup.
