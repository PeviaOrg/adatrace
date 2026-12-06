using AdaAstgen.Tests;
using AdaTrace.Generate;
using AdaTrace.Search;
using AdaTrace.Store;
using Relate.Net;

namespace AdaTrace.Spec.Tests;

/// <summary>Tokeneer built into a fresh Relate store in a temporary folder, once for all store tests.</summary>
public sealed class TokeneerStore : IDisposable
{
    private readonly TempDirectory dir = new();

    public TokeneerStore()
    {
        Graph = GraphSet.Load(Path.Combine(RepoPaths.Root, "data", "tokeneer", "generated"));
        Db = RelateDatabase.Open(Path.Combine(dir.Path, "store.cl"));
        Result = StoreBuilder.Build(Graph, Db);
        Conn = Db.Connect();
    }

    public GraphSet Graph { get; }
    public RelateDatabase Db { get; }
    public RelateConnection Conn { get; }
    public BuildResult Result { get; }

    public List<string> Ids(string cypher, object? parameters = null) =>
        Conn.Query(cypher, parameters).Select(r => r.Get<string>(0)!).ToList();

    public void Dispose()
    {
        Db.Dispose();
        dir.Dispose();
    }
}

/// <summary>adatrace build (docs/store.md): everything in one store, and the queries the agent will rely on.</summary>
public sealed class StoreTests(TokeneerStore store, TokeneerEmbeddings embeddings)
    : IClassFixture<TokeneerStore>, IClassFixture<TokeneerEmbeddings>
{
    [Fact]
    public void Every_node_and_relationship_of_every_layer_is_loaded()
    {
        Assert.Equal(1946 + 586 + 81 + 202, store.Result.Nodes); // code, trace, broken trace links, process
        foreach (var (label, count) in store.Result.NodesByLabel)
            Assert.Equal(count, store.Conn.Query($"MATCH (n:{label}) RETURN count(n)").Scalar<long>());
        foreach (var (type, count) in store.Result.EdgesByType)
            Assert.Equal(count, store.Conn.Query($"MATCH ()-[r:{type}]->() RETURN count(r)").Scalar<long>());
        Assert.Equal(store.Graph.Edges.Count, store.Conn.Query("MATCH ()-[r]->() RETURN count(r)").Scalar<long>());
    }

    [Fact]
    public void Ids_are_unique_per_label()
    {
        var ex = Assert.ThrowsAny<Exception>(() => store.Conn.Query("CREATE (:Requirement {id: 'req:FAU_GEN.1.1'})"));
        Assert.Contains("onstraint", ex.Message + ex.InnerException?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Code_nodes_carry_their_AI_summary_apart_from_the_source_comment()
    {
        var r = store.Conn.Query("MATCH (s:Subprogram {id: 'sub:Admin.AllowedOp(T;OpT)'}) RETURN s.doc, s.aiSummary, s.aiModel, s.layer").Single();
        Assert.StartsWith("AllowedOp", r.Get<string>(0), StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(r.Get<string>(1)));
        Assert.Equal(("gpt-5.5", "code"), (r.Get<string>(2), r.Get<string>(3)));
    }

    [Fact]
    public void The_vector_index_finds_the_near_duplicate_report()
    {
        var query = embeddings.Embedder.EmbedQuery(embeddings.Texts.Single(t => t.Id == "fault:S1").Text);

        var hits = store.Ids("""
            MATCH (n:Searchable)
            SEARCH n IN (VECTOR INDEX searchable_embedding FOR $q WHERE n.searchLabel = 'ProblemReport' LIMIT 3)
            SCORE AS score
            RETURN n.id ORDER BY score DESC
            """, new { q = CypherVector.FromSingles(query) });

        Assert.Equal(["fault:S1", "fault:S2"], hits.Take(2));
    }

    [Fact]
    public void One_query_goes_from_meaning_to_the_real_fault_through_the_code()
    {
        // Search by meaning, then traverse: the report most like S1, the code it mentions, other reports on that code.
        var query = embeddings.Embedder.EmbedQuery(embeddings.Texts.Single(t => t.Id == "fault:S1").Text);

        var found = store.Ids("""
            MATCH (n:Searchable)
            SEARCH n IN (VECTOR INDEX searchable_embedding FOR $q WHERE n.searchLabel = 'ProblemReport' LIMIT 3)
            MATCH (n)-[:MENTIONS]->(code:Subprogram)<-[:MENTIONS]-(other:ProblemReport)
            WHERE other <> n
            RETURN DISTINCT other.id
            """, new { q = CypherVector.FromSingles(query) });

        Assert.Equal(["fault:15"], found);
    }

    [Fact]
    public void Full_text_search_matches_words()
    {
        var hits = store.Ids("""
            MATCH (n:Searchable)
            SEARCH n IN (FULLTEXT INDEX searchable_text FOR 'fingerprint' LIMIT 20)
            RETURN n.id
            """);

        Assert.Contains("fault:7", hits); // "Fingerprint retries not required"
    }

    [Fact]
    public void The_stale_review_is_one_Cypher_pattern()
    {
        var stale = store.Conn.Query("""
            MATCH (r:Review)-[:REVIEWED]->(:Package)-[:CONTAINS]->(:Subprogram)<-[:MODIFIES]-(c:Commit)
            WHERE c.date > r.closedAt
            RETURN DISTINCT r.id, c.id
            """).Select(r => (r.Get<string>(0)!, r.Get<string>(1)!)).ToList();

        var planted = TokeneerPlanted.Expected(DefectKinds.StaleReview);
        Assert.Equal([(planted["review"][0], planted["commits"][0])], stale);
    }
}

/// <summary>The planted defects' expected answers, read from the committed process.json.</summary>
internal static class TokeneerPlanted
{
    public static Dictionary<string, List<string>> Expected(string kind)
    {
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepoPaths.Root, "data", "tokeneer", "generated", "process.json")));
        var defect = json.RootElement.GetProperty("planted").EnumerateArray().Single(d => d.GetProperty("kind").GetString() == kind);
        return defect.GetProperty("expected").EnumerateObject().ToDictionary(x => x.Name, x => x.Value.EnumerateArray().Select(v => v.GetString()!).ToList());
    }
}
