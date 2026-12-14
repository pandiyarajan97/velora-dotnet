using System.Threading.Channels;

namespace Velora.Api.Framework.Ai;

public sealed record RagIndexWorkItem(string Id, string Text, Dictionary<string, object?> Metadata);

/// <summary>BackgroundService processing queued RAG document embedding jobs via System.Threading.Channels.</summary>
public sealed class RagQueueService : BackgroundService
{
    private readonly Channel<RagIndexWorkItem> _channel = Channel.CreateUnbounded<RagIndexWorkItem>();
    private readonly VectorStore _vector;

    public RagQueueService(VectorStore vector)
    {
        _vector = vector;
    }

    public ValueTask EnqueueAsync(RagIndexWorkItem item, CancellationToken ct = default)
        => _channel.Writer.WriteAsync(item, ct);

    public int DrainSync()
    {
        int processed = 0;
        while (_channel.Reader.TryRead(out var item))
        {
            ProcessItem(item);
            processed++;
        }
        return processed;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var item in _channel.Reader.ReadAllAsync(stoppingToken))
        {
            ProcessItem(item);
        }
    }

    private void ProcessItem(RagIndexWorkItem item)
    {
        var chunks = VectorStore.ChunkText(item.Text);
        for (int i = 0; i < chunks.Count; i++)
        {
            var meta = new Dictionary<string, object?>(item.Metadata)
            {
                ["parent_id"] = item.Id,
                ["chunk_index"] = i
            };
            _vector.Upsert($"{item.Id}#{i}", chunks[i], meta);
        }
    }
}
