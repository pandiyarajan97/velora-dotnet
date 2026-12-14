using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Velora.Api.App.Models;
using Velora.Api.App.Providers;
using Velora.Api.App.Requests;
using Velora.Api.App.Seeders;
using Velora.Api.Framework;
using Velora.Api.Framework.Ai;
using Velora.Api.Framework.Database;

EnvLoader.Load(Path.Combine(Directory.GetCurrentDirectory(), ".env"));

var builder = WebApplication.CreateBuilder(args);

var appKey = EnvLoader.Env("APP_KEY", "base64:dmVsb3JhLWRvdG5ldC05LWVmLWNvcmUtMzItYnl0ZS1rZXk=");
var dbConn = EnvLoader.Env("DB_CONNECTION", "sqlite");
var dbPath = EnvLoader.Env("DB_DATABASE", "storage/database/velora.db");

builder.Services.AddOpenApi();

if (string.Equals(dbConn, "inmemory", StringComparison.OrdinalIgnoreCase))
{
    var memName = string.IsNullOrEmpty(dbPath) ? "VeloraInMemory" : dbPath;
    builder.Services.AddDbContext<VeloraDbContext>(opt => opt.UseInMemoryDatabase(memName));
}
else
{
    var fullDbPath = Path.IsPathRooted(dbPath) ? dbPath : Path.Combine(builder.Environment.ContentRootPath, dbPath);
    Directory.CreateDirectory(Path.GetDirectoryName(fullDbPath)!);
    builder.Services.AddDbContext<VeloraDbContext>(opt => opt.UseSqlite($"Data Source={fullDbPath}"));
}

var hashMgr = new HashManager();
builder.Services.AddSingleton(hashMgr);
builder.Services.AddSingleton(new Encrypter(appKey));
builder.Services.AddSingleton(new Gate());
builder.Services.AddSingleton(sp => new AuthManager(appKey, sp.GetRequiredService<HashManager>()));
builder.Services.AddSingleton<VectorStore>();
builder.Services.AddSingleton<RagQueueService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<RagQueueService>());
builder.Services.AddSingleton<McpServer>();

var providers = new List<IVeloraServiceProvider>();
builder.Services.AddVeloraProvider<AppServiceProvider>(builder.Configuration, providers);

var app = builder.Build();

foreach (var p in providers)
{
    p.Boot(app.Services);
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<VeloraDbContext>();
    db.Database.EnsureCreated();
    await DatabaseSeeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<HashManager>());
}

// Handle Craft-style CLI arguments: dotnet run -- route:list | mcp:tools | db:seed
if (args.Length > 0 && args[0] is "route:list" or "mcp:tools" or "db:seed")
{
    if (args[0] == "mcp:tools")
    {
        var mcpCli = app.Services.GetRequiredService<McpServer>();
        foreach (var t in mcpCli.ListTools())
        {
            Console.WriteLine(JsonSerializer.Serialize(t));
        }
        return;
    }
    if (args[0] == "db:seed")
    {
        using var scope = app.Services.CreateScope();
        await DatabaseSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<VeloraDbContext>(),
            scope.ServiceProvider.GetRequiredService<HashManager>());
        Console.WriteLine("Database seeding completed.");
        return;
    }
}

app.MapOpenApi();

app.MapGet("/", () => Results.Content("""
<!doctype html><html><body style="font-family:system-ui;max-width:760px;margin:48px auto;padding:0 20px">
<h1>Velora .NET 9 + Entity Framework Core</h1>
<p>Laravel-inspired C# architecture with EF Core SoftDeletes, Sanctum/JWT Auth, OpenAPI, SSE Streaming, MCP &amp; RAG Queue.</p>
<p><a href="/openapi/v1.json">/openapi/v1.json</a> &middot; <a href="/health">/health</a></p>
</body></html>
""", "text/html"));

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    runtime = "dotnet-9-efcore",
    timestamp = DateTimeOffset.UtcNow
}));

// Built-in MCP JSON-RPC 2.0 Server
app.MapPost("/mcp", async (JsonElement payload, McpServer mcp) =>
{
    var resp = await mcp.HandleRpcAsync(payload);
    return Results.Ok(resp);
});

var api = app.MapGroup("/api");

// AI SSE Token Streaming & Background RAG Queue
api.MapGet("/ai/stream", async (HttpContext ctx, VectorStore vector, string? prompt) =>
{
    var q = string.IsNullOrWhiteSpace(prompt) ? "Hello Velora .NET" : prompt;
    var contextDocs = vector.Search(q, 3);
    var text = contextDocs.Count > 0
        ? $"Based on {contextDocs.Count} context snippet(s): {q}"
        : $"Velora .NET AI response for: {q}";

    ctx.Response.ContentType = "text/event-stream; charset=utf-8";
    ctx.Response.Headers.CacheControl = "no-cache";
    var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    for (int i = 0; i < words.Length; i++)
    {
        var json = JsonSerializer.Serialize(new { token = words[i] + " ", index = i });
        await ctx.Response.WriteAsync($"data: {json}\n\n", ctx.RequestAborted);
    }
    await ctx.Response.WriteAsync("data: [DONE]\n\n", ctx.RequestAborted);
    await ctx.Response.Body.FlushAsync(ctx.RequestAborted);
});

api.MapPost("/ai/rag/index", async (RagIndexRequest req, RagQueueService queue) =>
{
    if (RequestValidator.Validate(req) is { } err) return err;
    await queue.EnqueueAsync(new RagIndexWorkItem(req.Id, req.Text, req.Metadata ?? []));
    return Results.Ok(new { queued = true, id = req.Id });
});

api.MapGet("/ai/rag/query", (VectorStore vector, string? q, int top_k = 3) =>
    Results.Ok(new { query = q ?? "", results = vector.Search(q ?? "", top_k) }));

// Auth Endpoints
api.MapPost("/auth/register", async (
    RegisterRequest req,
    VeloraDbContext db,
    HashManager hash,
    AuthManager auth) =>
{
    if (RequestValidator.Validate(req, r => r.Password != r.PasswordConfirmation
        ? new Dictionary<string, string[]> { ["password"] = ["The password confirmation does not match."] }
        : null) is { } err)
    {
        return err;
    }

    if (await db.Users.AnyAsync(u => u.Email == req.Email))
    {
        return Results.Json(new
        {
            message = "The given data was invalid.",
            errors = new Dictionary<string, string[]> { ["email"] = ["The email has already been taken."] }
        }, statusCode: StatusCodes.Status422UnprocessableEntity);
    }

    var user = new User
    {
        Name = req.Name,
        Email = req.Email,
        PasswordHash = hash.Make(req.Password),
        Role = "member"
    };
    db.Users.Add(user);
    await db.SaveChangesAsync();

    var token = await auth.IssueTokenAsync(db, user);
    return Results.Created($"/api/users/{user.Id}", new { user, token });
});

api.MapPost("/auth/login", async (LoginRequest req, VeloraDbContext db, AuthManager auth) =>
{
    if (RequestValidator.Validate(req) is { } err) return err;
    var user = await auth.AttemptAsync(db, req.Email, req.Password);
    if (user is null) return Results.Json(new { message = "Invalid credentials." }, statusCode: 401);
    var token = await auth.IssueTokenAsync(db, user);
    return Results.Ok(new { user, token });
});

// Post Endpoints (EF Core Query + SoftDelete + Gate Policies)
api.MapGet("/posts", async (VeloraDbContext db, int page = 1) =>
{
    var res = await db.Posts
        .Where(p => p.Published)
        .OrderByDescending(p => p.Id)
        .PaginateAsync(10, page);
    return Results.Ok(res);
});

api.MapGet("/posts/{id:int}", async (int id, VeloraDbContext db) =>
{
    var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == id);
    return post is null
        ? Results.NotFound(new { message = "Resource not found." })
        : Results.Ok(new { data = post });
});

api.MapPost("/posts", async (
    HttpContext http,
    StorePostRequest req,
    VeloraDbContext db,
    AuthManager auth) =>
{
    var user = await auth.VerifyTokenAsync(db, http.Request.Headers.Authorization);
    if (user is null) return Results.Json(new { message = "Unauthenticated." }, statusCode: 401);
    if (RequestValidator.Validate(req) is { } err) return err;

    var slugBase = Regex.Replace(req.Title.ToLowerInvariant().Trim(), @"[^a-z0-9]+", "-").Trim('-');
    var post = new Post
    {
        UserId = user.Id,
        Title = req.Title,
        Slug = $"{slugBase}-{Guid.NewGuid().ToString("N")[..5]}",
        Body = req.Body,
        Published = req.Published
    };
    db.Posts.Add(post);
    await db.SaveChangesAsync();
    return Results.Created($"/api/posts/{post.Id}", new { data = post });
});

api.MapPut("/posts/{id:int}", async (
    int id,
    HttpContext http,
    UpdatePostRequest req,
    VeloraDbContext db,
    AuthManager auth,
    Gate gate) =>
{
    var user = await auth.VerifyTokenAsync(db, http.Request.Headers.Authorization);
    if (user is null) return Results.Json(new { message = "Unauthenticated." }, statusCode: 401);

    var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == id);
    if (post is null) return Results.NotFound(new { message = "Resource not found." });
    if (!gate.Allows(user, "update", post))
        return Results.Json(new { message = "This action is unauthorized." }, statusCode: 403);
    if (RequestValidator.Validate(req) is { } err) return err;

    if (req.Title is not null) post.Title = req.Title;
    if (req.Body is not null) post.Body = req.Body;
    if (req.Published.HasValue) post.Published = req.Published.Value;
    await db.SaveChangesAsync();
    return Results.Ok(new { data = post });
});

api.MapDelete("/posts/{id:int}", async (
    int id,
    HttpContext http,
    VeloraDbContext db,
    AuthManager auth,
    Gate gate) =>
{
    var user = await auth.VerifyTokenAsync(db, http.Request.Headers.Authorization);
    if (user is null) return Results.Json(new { message = "Unauthenticated." }, statusCode: 401);

    var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == id);
    if (post is null) return Results.NotFound(new { message = "Resource not found." });
    if (!gate.Allows(user, "delete", post))
        return Results.Json(new { message = "This action is unauthorized." }, statusCode: 403);

    post.SoftDelete();
    await db.SaveChangesAsync();
    return Results.NoContent();
});

if (args.Length > 0 && args[0] == "route:list")
{
    var endpoints = app.Services.GetRequiredService<EndpointDataSource>();
    foreach (var ep in endpoints.Endpoints.OfType<RouteEndpoint>())
    {
        var methods = string.Join("|", ep.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["ANY"]);
        Console.WriteLine($"{methods,-14} {ep.RoutePattern.RawText}");
    }
    return;
}

app.Run();

public partial class Program { }
