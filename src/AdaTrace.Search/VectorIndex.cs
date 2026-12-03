namespace AdaTrace.Search;

/// <summary>A search hit: node id, label and cosine similarity.</summary>
public sealed record Hit(string Id, string Label, float Score);

/// <summary>
/// Exact nearest-neighbour search over a committed embedding set: a full scan, which is instant at a few thousand
/// vectors. In the graph store the same vectors sit in a Relate vector index; this one serves tests and the CLI.
/// </summary>
public sealed class VectorIndex(EmbeddingSet set)
{
    public IReadOnlyList<Hit> Search(float[] query, int k, params string[] labels) =>
        set.Items
            .Where(e => labels.Length == 0 || labels.Contains(e.Label))
            .Select(e => new Hit(e.Id, e.Label, Embedder.Similarity(query, e.Vector)))
            .OrderByDescending(h => h.Score).ThenBy(h => h.Id, StringComparer.Ordinal)
            .Take(k)
            .ToList();
}
