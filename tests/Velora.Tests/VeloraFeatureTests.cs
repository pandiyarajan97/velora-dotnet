using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Velora.Api.Framework;
using Velora.Api.Framework.Ai;
using Xunit;

namespace Velora.Tests;

public class VeloraFeatureTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public VeloraFeatureTests(WebApplicationFactory<Program> factory)
    {
        Environment.SetEnvironmentVariable("DB_CONNECTION", "inmemory");
        Environment.SetEnvironmentVariable("DB_DATABASE", $"VeloraTest_{Guid.NewGuid():N}");
        _factory = factory;
    }

    [Fact]
    public void Security_Encrypter_And_Hash_Work()
    {
        var hash = new HashManager();
        var encoded = hash.Make("secret123");
        Assert.True(hash.Check("secret123", encoded));
        Assert.False(hash.Check("wrong", encoded));

        var enc = new Encrypter("base64:dmVsb3JhLWRvdG5ldC05LWVmLWNvcmUtMzItYnl0ZS1rZXk=");
        var cipher = enc.Encrypt("velora-dotnet-9");
        Assert.Equal("velora-dotnet-9", enc.Decrypt(cipher));
    }

    [Fact]
    public async Task FullStack_Auth_EfCore_Policies_OpenApi_Sse_Rag_Mcp()
    {
        using var client = _factory.CreateClient();

        // 1. Health & OpenAPI
        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        var openApi = await client.GetStringAsync("/openapi/v1.json");
        Assert.Contains("/api/posts", openApi);

        // 2. Validation 422
        var badReg = await client.PostAsJsonAsync("/api/auth/register", new { name = "A", email = "bad", password = "12" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badReg.StatusCode);

        // 3. Register Ada
        var reg = await client.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Ada Lovelace",
            email = "ada@velora.dev",
            password = "secret123",
            password_confirmation = "secret123"
        });
        Assert.Equal(HttpStatusCode.Created, reg.StatusCode);
        var regJson = await reg.Content.ReadFromJsonAsync<JsonElement>();
        var token = regJson.GetProperty("token").GetString()!;

        // 4. Create Post via EF Core
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var created = await client.PostAsJsonAsync("/api/posts", new
        {
            title = "Entity Framework Core with Laravel DX",
            body = "Global soft-delete filters, automatic timestamps, and policy gates."
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdJson = await created.Content.ReadFromJsonAsync<JsonElement>();
        var postId = createdJson.GetProperty("data").GetProperty("id").GetInt32();

        // 5. Bob cannot update Ada's post (403 Policy check)
        using var bobClient = _factory.CreateClient();
        var bobReg = await bobClient.PostAsJsonAsync("/api/auth/register", new
        {
            name = "Bob",
            email = "bob@velora.dev",
            password = "secret123",
            password_confirmation = "secret123"
        });
        var bobToken = (await bobReg.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        bobClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bobToken);

        var hijack = await bobClient.PutAsJsonAsync($"/api/posts/{postId}", new { title = "Hijacked" });
        Assert.Equal(HttpStatusCode.Forbidden, hijack.StatusCode);

        // 6. Ada soft-deletes her post (filtered out by EF Core global query filter)
        var del = await client.DeleteAsync($"/api/posts/{postId}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
        var afterDel = await client.GetAsync($"/api/posts/{postId}");
        Assert.Equal(HttpStatusCode.NotFound, afterDel.StatusCode);

        // 7. RAG Background Queue + SSE + MCP Server
        var idx = await client.PostAsJsonAsync("/api/ai/rag/index", new
        {
            id = "doc-dotnet",
            text = "Velora .NET 9 supports Entity Framework Core, SSE token streaming, MCP JSON-RPC, and RAG queues."
        });
        Assert.Equal(HttpStatusCode.OK, idx.StatusCode);

        var queue = _factory.Services.GetRequiredService<RagQueueService>();
        queue.DrainSync();
        var vector = _factory.Services.GetRequiredService<VectorStore>();
        Assert.True(vector.Count >= 1);

        var sse = await client.GetAsync("/api/ai/stream?prompt=Hello+DotNet");
        Assert.Equal(HttpStatusCode.OK, sse.StatusCode);
        Assert.Equal("text/event-stream", sse.Content.Headers.ContentType?.MediaType);
        Assert.Contains("data: [DONE]", await sse.Content.ReadAsStringAsync());

        var mcp = await client.PostAsJsonAsync("/mcp", new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/call",
            @params = new { name = "rag.search", arguments = new { query = "MCP JSON-RPC" } }
        });
        Assert.Equal(HttpStatusCode.OK, mcp.StatusCode);
        Assert.Contains("doc-dotnet#0", await mcp.Content.ReadAsStringAsync());
    }
}
