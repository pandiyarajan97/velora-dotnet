using Microsoft.EntityFrameworkCore;
using Velora.Api.App.Models;
using Velora.Api.Framework;
using Velora.Api.Framework.Database;

namespace Velora.Api.App.Seeders;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(VeloraDbContext db, HashManager hash, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(ct)) return;

        var admin = new User
        {
            Name = "Taylor Otwell",
            Email = "taylor@velora.dev",
            PasswordHash = hash.Make("secret123"),
            Role = "admin"
        };
        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);

        db.Posts.Add(new Post
        {
            UserId = admin.Id,
            Title = "Welcome to Velora .NET 9 + Entity Framework Core",
            Slug = "welcome-to-velora-dotnet",
            Body = "Laravel-inspired architecture on ASP.NET Core 9, Entity Framework Core, OpenAPI, SSE Streaming, MCP, and RAG Queues.",
            Published = true
        });
        await db.SaveChangesAsync(ct);
    }
}
