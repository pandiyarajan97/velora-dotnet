using System.Collections.Concurrent;

namespace Velora.Api.Framework.Ai;

public sealed record VectorSearchResult(
    string Id,
    string Text,
    Dictionary<string, object?> Metadata,
    double Score);

/// <summary>Zero-dependency deterministic embeddings & cosine similarity VectorStore for RAG.</summary>
public sealed class VectorStore
{
    private sealed record VectorEntry(string Id, string Text, Dictionary<string, object?> Metadata, double[] Embedding);
    private readonly ConcurrentDictionary<string, VectorEntry> _docs = new();

    public static double[] EmbedText(string text, int dims = 64)
    {
        var vec = new double[dims];
        var cleaned = new string((text ?? string.Empty).ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());

        foreach (var tok in cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (var ch in tok)
                {
                    h ^= ch;
                    h *= 16777619;
                }
                vec[h % (uint)dims] += 1.0;

                if (tok.Length >= 3)
                {
                    for (int i = 0; i <= tok.Length - 3; i++)
                    {
                        uint th = 5381;
                        for (int j = i; j < i + 3; j++) th = ((th << 5) + th) + tok[j];
                        vec[th % (uint)dims] += 0.5;
                    }
                }
            }
        }

        var norm = Math.Sqrt(vec.Sum(v => v * v));
        if (norm > 0)
        {
            for (int i = 0; i < dims; i++) vec[i] /= norm;
        }
        return vec;
    }

    public static List<string> ChunkText(string text, int maxChars = 400)
    {
        var chunks = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return chunks;
        var curr = string.Empty;
        foreach (var w in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (curr.Length > 0 && curr.Length + w.Length + 1 > maxChars)
            {
                chunks.Add(curr);
                curr = w;
            }
            else
            {
                curr = curr.Length > 0 ? $"{curr} {w}" : w;
            }
        }
        if (curr.Length > 0) chunks.Add(curr);
        return chunks;
    }

    public void Upsert(string id, string text, Dictionary<string, object?>? metadata = null)
    {
        _docs[id] = new VectorEntry(id, text, metadata ?? [], EmbedText(text));
    }

    public IReadOnlyList<VectorSearchResult> Search(string query, int topK = 5)
    {
        var qVec = EmbedText(query);
        return _docs.Values
            .Select(d => new VectorSearchResult(
                d.Id,
                d.Text,
                d.Metadata,
                Math.Round(Cosine(qVec, d.Embedding), 6)))
            .OrderByDescending(r => r.Score)
            .Take(Math.Max(1, topK))
            .ToList();
    }

    public int Count => _docs.Count;

    private static double Cosine(double[] a, double[] b)
    {
        double dot = 0;
        var n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++) dot += a[i] * b[i];
        return dot;
    }
}
