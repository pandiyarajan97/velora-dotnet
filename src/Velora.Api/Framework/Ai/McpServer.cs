using System.Text.Json;

namespace Velora.Api.Framework.Ai;

public sealed record McpToolDefinition(
    string Name,
    string Description,
    object InputSchema,
    Func<JsonElement?, Task<object?>> Handler);

/// <summary>Built-in MCP (Model Context Protocol) JSON-RPC 2.0 Server.</summary>
public sealed class McpServer
{
    private readonly Dictionary<string, McpToolDefinition> _tools = new(StringComparer.Ordinal);

    public McpServer(VectorStore vector, EndpointDataSource endpoints)
    {
        RegisterTool(
            "rag.search",
            "Semantic similarity search over indexed Velora VectorStore documents.",
            new
            {
                type = "object",
                properties = new
                {
                    query = new { type = "string", description = "Search query" },
                    topK = new { type = "integer", description = "Number of results" }
                },
                required = new[] { "query" }
            },
            args =>
            {
                var q = args?.TryGetProperty("query", out var qEl) == true ? qEl.GetString() ?? "" : "";
                var topK = args?.TryGetProperty("topK", out var kEl) == true && kEl.TryGetInt32(out var k) ? k : 5;
                return Task.FromResult<object?>(vector.Search(q, topK));
            });

        RegisterTool(
            "routes.list",
            "List all HTTP endpoints registered in ASP.NET Core / Velora.",
            new { type = "object", properties = new { } },
            _ =>
            {
                var routes = endpoints.Endpoints
                    .OfType<RouteEndpoint>()
                    .Select(e => new
                    {
                        route = e.RoutePattern.RawText,
                        methods = e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []
                    })
                    .ToList();
                return Task.FromResult<object?>(routes);
            });
    }

    public void RegisterTool(string name, string description, object schema, Func<JsonElement?, Task<object?>> handler)
    {
        _tools[name] = new McpToolDefinition(name, description, schema, handler);
    }

    public IReadOnlyList<object> ListTools() =>
        _tools.Values.Select(t => (object)new { name = t.Name, description = t.Description, inputSchema = t.InputSchema }).ToList();

    public async Task<object> HandleRpcAsync(JsonElement payload)
    {
        var jsonrpc = payload.TryGetProperty("jsonrpc", out var jEl) ? jEl.GetString() ?? "2.0" : "2.0";
        object? id = payload.TryGetProperty("id", out var idEl) ? idEl.Clone() : null;
        var method = payload.TryGetProperty("method", out var mEl) ? mEl.GetString() ?? "" : "";
        JsonElement? @params = payload.TryGetProperty("params", out var pEl) ? pEl : null;

        if (method == "initialize")
        {
            return new
            {
                jsonrpc,
                id,
                result = new
                {
                    protocolVersion = "2024-11-05",
                    capabilities = new { tools = new { } },
                    serverInfo = new { name = "velora-dotnet-mcp", version = "1.0.0" }
                }
            };
        }

        if (method == "tools/list")
        {
            return new { jsonrpc, id, result = new { tools = ListTools() } };
        }

        if (method == "tools/call")
        {
            var toolName = @params?.TryGetProperty("name", out var nEl) == true ? nEl.GetString() ?? "" : "";
            if (!_tools.TryGetValue(toolName, out var tool))
            {
                return new { jsonrpc, id, error = new { code = -32601, message = $"Unknown tool: {toolName}" } };
            }
            JsonElement? args = @params?.TryGetProperty("arguments", out var aEl) == true ? aEl : null;
            var result = await tool.Handler(args);
            var text = result is string s ? s : JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
            return new
            {
                jsonrpc,
                id,
                result = new { content = new[] { new { type = "text", text } } }
            };
        }

        return new { jsonrpc, id, error = new { code = -32601, message = $"Method not found: {method}" } };
    }
}
