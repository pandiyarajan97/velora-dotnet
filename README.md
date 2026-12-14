# Velora .NET (C# + Entity Framework Core)

**An enterprise-grade, Laravel-inspired ASP.NET Core 9 & Entity Framework Core framework with Sanctum/JWT Auth, Global SoftDeletes, OpenAPI, SSE Token Streaming, Built-in MCP Server, and Background RAG Queue.**

---

## Feature Parity Matrix

| Domain | Velora .NET Component | Key Capabilities |
| :--- | :--- | :--- |
| **Core & DI** | `IVeloraServiceProvider`, `EnvLoader` | Modular `Register()` / `Boot()` lifecycle over ASP.NET Core DI + `.env` loader |
| **ORM & Database** | `VeloraDbContext`, `BaseEntity`, `EloquentExtensions` | Entity Framework Core 9 (SQLite & InMemory), automatic `CreatedAt`/`UpdatedAt`, global `ISoftDeletable` query filter, `PaginateAsync()`, `SoftDelete()`, `Restore()` |
| **Validation & API** | `RequestValidator`, `Microsoft.AspNetCore.OpenApi` | DataAnnotations validation returning Laravel-format `422 { message, errors }`, built-in `/openapi/v1.json` |
| **Security & Auth** | `HashManager`, `Encrypter`, `AuthManager`, `Gate` | PBKDF2-HMAC-SHA256 password hashing, `AES-256-GCM` encryption, Sanctum-style `PersonalAccessToken` + HS256 JWT, `Gate.Policy<T>()` authorization |
| **AI-Native & MCP** | `VectorStore`, `RagQueueService`, `McpServer` | `GET /api/ai/stream` SSE LLM token streaming, `POST /mcp` JSON-RPC 2.0 server (`rag.search`, `routes.list`), `BackgroundService` + `Channel<T>` RAG embedding queue |

---

## Quick Start (Requires .NET 9 SDK)

```bash
# Install .NET SDK on macOS if not already installed:
# brew install --cask dotnet-sdk

cd velora-dotnet
cp .env.example .env

# Run xUnit full-stack tests
dotnet test

# Inspect routes or MCP tools
dotnet run --project src/Velora.Api -- route:list
dotnet run --project src/Velora.Api -- mcp:tools

# Start the API server (OpenAPI at /openapi/v1.json)
dotnet run --project src/Velora.Api
```

## Documentation

- [Developer Guide](docs/developer-guide.md)
