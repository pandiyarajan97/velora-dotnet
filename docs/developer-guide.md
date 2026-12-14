# Velora .NET — Developer Guide

## 1. Entity Framework Core with Laravel Conventions

`VeloraDbContext` automatically tracks `CreatedAt` / `UpdatedAt` on `ITimestamped` entities and applies a global `ISoftDeletable` query filter (`DeletedAt == null`) across every entity:

```csharp
var page = await db.Posts
    .Where(p => p.Published)
    .OrderByDescending(p => p.Id)
    .PaginateAsync(10, page: 1);

post.SoftDelete();
await db.SaveChangesAsync();
```

## 2. Policies (`Gate`) & Sanctum/JWT Auth

```csharp
gate.Policy<Post>("update", (user, post) =>
    user is not null && post is not null && (user.Role == "admin" || post.UserId == user.Id));
```

## 3. AI SSE Streaming, MCP Server & Background RAG Queue

- `GET /api/ai/stream?prompt=...` — SSE token streaming (`text/event-stream`)
- `POST /api/ai/rag/index` — Enqueues `RagIndexWorkItem` into `RagQueueService` (`BackgroundService` + `Channel<T>`)
- `GET /api/ai/rag/query?q=...` — Cosine similarity search in `VectorStore`
- `POST /mcp` — MCP JSON-RPC 2.0 endpoint (`initialize`, `tools/list`, `tools/call`)
