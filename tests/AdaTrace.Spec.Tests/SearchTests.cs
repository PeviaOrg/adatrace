using System.Text.Json;
using AdaAstgen.Tests;
using AdaTrace.Search;

namespace AdaTrace.Spec.Tests;

/// <summary>Tokeneer's committed embeddings and the local model, loaded once.</summary>
public sealed class TokeneerEmbeddings : IDisposable
{
    public static readonly string Generated = Path.Combine(RepoPaths.Root, "data", "tokeneer", "generated");

    public EmbeddingSet Committed { get; } = EmbeddingStore.Read(Path.Combine(Generated, "embeddings.json"));
    public IReadOnlyList<EmbeddingText> Texts { get; } = EmbeddingTexts.Build(
        Path.Combine(Generated, "code.graph.json"), Path.Combine(Generated, "trace.json"), Path.Combine(Generated, "summaries.json"),
        Path.Combine(Generated, "process.json"));
    public Embedder Embedder { get; } = new(EmbeddingModels.BgeSmall());

    public void Dispose() => Embedder.Dispose();
}

/// <summary>Semantic search (docs/schema/embeddings-v1.md): local model, committed vectors, candidates never evidence.</summary>
public sealed class SearchTests(TokeneerEmbeddings tokeneer) : IClassFixture<TokeneerEmbeddings>
{
    [Fact]
    public void Committed_embeddings_are_current()
    {
        // Every text has a vector made from exactly that text by the committed model, and nothing else is stored.
        var stored = tokeneer.Committed.Items.ToDictionary(e => e.Id);
        var stale = tokeneer.Texts
            .Where(t => !stored.TryGetValue(t.Id, out var e) || e.TextHash != EmbeddingStore.TextHash(tokeneer.Embedder.Name, t.Text) || e.Label != t.Label)
            .Select(t => t.Id).ToList();

        Assert.True(stale.Count == 0, $"{stale.Count} missing or stale, e.g. {string.Join(", ", stale.Take(5))}. " +
                                      "Regenerate: dotnet run --project src/AdaTrace.Cli -- embed --project data/tokeneer");
        Assert.Equal(tokeneer.Texts.Count, tokeneer.Committed.Items.Count);
        Assert.Equal(tokeneer.Embedder.Name, tokeneer.Committed.Model);
        Assert.Equal(384, tokeneer.Committed.Dimensions);
    }

    [Fact]
    public void Every_kind_of_node_is_searchable()
    {
        var counts = tokeneer.Texts.GroupBy(t => t.Label).ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(617, counts["Subprogram"]);
        Assert.Equal(63, counts["Package"]);
        Assert.Equal(217, counts["Requirement"]);
        Assert.Equal(33, counts["SystemTest"]);
        Assert.Equal(54 + 2, counts["ProblemReport"]); // Tokeneer's fault log and the two synthetic reports
        Assert.True(counts["DesignUnit"] > 140 && counts["SpecUnit"] > 100);
    }

    [Fact]
    public void This_machine_reproduces_the_committed_vectors()
    {
        // Queries are embedded at run time on the user's machine; they must land in the same space as the committed
        // vectors. Int8 kernels differ by CPU (AVX2, AVX-512 VNNI, NEON), so bits differ: CI measured cosine 0.998 between
        // Windows x64 and Linux/macOS. What must hold is that every 50th text, re-embedded here, is still nearest to its
        // own committed vector.
        var stored = tokeneer.Committed.Items.ToDictionary(e => e.Id);
        var index = new VectorIndex(tokeneer.Committed);
        var sample = tokeneer.Texts.Where((_, i) => i % 50 == 0).ToList();

        Assert.All(sample, t =>
        {
            var vector = tokeneer.Embedder.EmbedDocument(t.Text);
            Assert.InRange(Embedder.Similarity(vector, stored[t.Id].Vector), 0.995f, 1.001f);
            var nearest = index.Search(vector, 1).Single();
            Assert.True(nearest.Id == t.Id || nearest.Score - Embedder.Similarity(vector, stored[t.Id].Vector) < 1e-6f, $"{t.Id}: nearest is {nearest.Id}");
        });
    }

    [Fact]
    public void Requirement_text_finds_the_code_that_implements_it()
    {
        // Ground truth: subprograms whose Traceto chain reaches a requirement. Measured 35% when the model was chosen
        // (models/bge-small-en-v1.5/README.md); the floor catches a regression in summaries, texts or the model.
        var truth = KnownCode();
        var index = new VectorIndex(tokeneer.Committed);
        var text = tokeneer.Texts.ToDictionary(t => t.Id, t => t.Text);

        var found = truth.Count(r => index.Search(tokeneer.Embedder.EmbedQuery(text[r.Key]), 10, "Subprogram", "Package").Any(h => r.Value.Contains(h.Id)));

        Assert.Equal(85, truth.Count);
        Assert.InRange((double)found / truth.Count, 0.30, 1.0);
    }

    [Fact]
    public void Search_filters_by_label_and_ranks_by_similarity()
    {
        var query = tokeneer.Embedder.EmbedQuery("the door alarm sounds when the door is left open");

        var hits = new VectorIndex(tokeneer.Committed).Search(query, 5, "DesignUnit");

        Assert.Equal(5, hits.Count);
        Assert.All(hits, h => Assert.Equal("DesignUnit", h.Label));
        Assert.Equal(hits.OrderByDescending(h => h.Score).Select(h => h.Id), hits.Select(h => h.Id));
        Assert.Contains(hits, h => h.Id.Contains("Alarm", StringComparison.Ordinal));
    }

    [Fact]
    public void A_new_report_finds_its_duplicate_by_meaning_and_the_real_fault_only_through_the_graph()
    {
        // The planted near-duplicates (ground-truth.md): S1 is untriaged, S2 mentions the code, fault 15 is Tokeneer's.
        var text = tokeneer.Texts.Single(t => t.Id == "fault:S1").Text;
        var hits = new VectorIndex(tokeneer.Committed).Search(tokeneer.Embedder.EmbedQuery(text), 100, "ProblemReport")
            .Where(h => h.Id != "fault:S1").ToList();

        // S2 stands out; fault 15 (titled only by a subprogram name) is lost in a pack of unrelated faults scoring
        // 0.55-0.60, whose order shifts by CPU (measured 5th on CI, 6th on Windows x64). So: several unrelated
        // faults outrank it, and it trails S2 clearly.
        Assert.Equal("fault:S2", hits[0].Id);
        var fault15 = hits.FindIndex(h => h.Id == "fault:15");
        Assert.True(fault15 >= 4, $"fault:15 ranked {fault15}");
        Assert.True(hits[0].Score - hits[fault15].Score > 0.1f);

        using var process = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TokeneerEmbeddings.Generated, "process.json")));
        using var trace = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TokeneerEmbeddings.Generated, "trace.json")));
        IEnumerable<(string From, string To)> Mentions(JsonDocument d) => d.RootElement.GetProperty("edges").EnumerateArray()
            .Where(e => e.GetProperty("type").GetString() == "MENTIONS").Select(e => (e.GetProperty("from").GetString()!, e.GetProperty("to").GetString()!));
        var code = Mentions(process).Where(m => m.From == "fault:S2").Select(m => m.To).ToHashSet();
        Assert.Contains(Mentions(trace), m => m.From == "fault:15" && code.Contains(m.To));
    }

    [Fact]
    public void Store_round_trips_vectors_bit_for_bit()
    {
        using var dir = new TempDirectory();
        var path = Path.Combine(dir.Path, "embeddings.json");
        var set = new EmbeddingSet("m", 3, [new Embedding("sub:B", "Subprogram", "h2", [0.1f, -0f, float.Epsilon]), new Embedding("req:A", "Requirement", "h1", [1, 2, 3])]);

        File.WriteAllBytes(path, EmbeddingStore.Write(set));
        var read = EmbeddingStore.Read(path);

        Assert.Equal(["req:A", "sub:B"], read.Items.Select(e => e.Id));
        Assert.Equal(set.Items[0].Vector, read.Items[1].Vector);
        Assert.Equal(EmbeddingStore.Write(set), EmbeddingStore.Write(read));
    }

    private static Dictionary<string, HashSet<string>> KnownCode()
    {
        using var trace = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TokeneerEmbeddings.Generated, "trace.json")));
        var withText = trace.RootElement.GetProperty("nodes").EnumerateArray()
            .Where(n => n.GetProperty("label").GetString() == "Requirement" && n.GetProperty("props").TryGetProperty("text", out _))
            .Select(n => n.GetProperty("id").GetString()!).ToHashSet();
        var next = trace.RootElement.GetProperty("edges").EnumerateArray().Where(e => e.GetProperty("type").GetString() == "TRACES_TO")
            .GroupBy(e => e.GetProperty("from").GetString()!).ToDictionary(g => g.Key, g => g.Select(e => e.GetProperty("to").GetString()!).ToList());
        IEnumerable<string> Requirements(string from, int depth) => depth > 6 || !next.TryGetValue(from, out var tos)
            ? [] : tos.SelectMany(t => t.StartsWith("req:", StringComparison.Ordinal) ? [t] : Requirements(t, depth + 1));

        var truth = new Dictionary<string, HashSet<string>>();
        foreach (var sub in next.Keys.Where(k => k.StartsWith("sub:", StringComparison.Ordinal)))
            foreach (var req in Requirements(sub, 0).Where(withText.Contains).Distinct())
                (truth.TryGetValue(req, out var subs) ? subs : truth[req] = []).Add(sub);
        return truth;
    }
}
