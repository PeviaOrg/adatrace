namespace AdaTrace.Search;

/// <summary>Embeds a set of texts in parallel; the result is in id order whatever the scheduling.</summary>
public static class EmbeddingWriter
{
    public static EmbeddingSet Embed(IReadOnlyList<EmbeddingText> texts, Embedder embedder)
    {
        var vectors = new float[texts.Count][];
        Parallel.For(0, texts.Count, i => vectors[i] = embedder.EmbedDocument(texts[i].Text));
        var items = texts.Select((t, i) => new Embedding(t.Id, t.Label, EmbeddingStore.TextHash(embedder.Name, t.Text), vectors[i])).ToList();
        return new EmbeddingSet(embedder.Name, vectors.FirstOrDefault()?.Length ?? 0, items);
    }
}
