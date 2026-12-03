using System.Diagnostics;
using System.Text.RegularExpressions;
using Relate.Net;

namespace AdaTrace.Store;

/// <summary>Counts and timings of one build.</summary>
public sealed record BuildResult(int Nodes, int Edges, IReadOnlyDictionary<string, int> NodesByLabel, IReadOnlyDictionary<string, int> EdgesByType, TimeSpan Elapsed);

/// <summary>
/// Loads a <see cref="GraphSet"/> into a Relate store: a uniqueness constraint on id for every label, nodes in
/// batches per label, relationships in batches per (type, from label, to label) matched by id, then the vector
/// index over every embedded node and a full-text index over the same text. Every batch's count is checked, so a
/// relationship whose ends weren't found fails the build instead of going missing.
/// </summary>
public static partial class StoreBuilder
{
    public const string VectorIndex = "searchable_embedding";
    public const string FulltextIndex = "searchable_text";
    private const int NodeBatch = 1000;
    private const int EdgeBatch = 5000;

    public static BuildResult Build(GraphSet graph, RelateDatabase db)
    {
        var clock = Stopwatch.StartNew();
        using var conn = db.Connect();

        var labels = graph.Nodes.Select(n => n.Label).Distinct().Order(StringComparer.Ordinal).ToList();
        foreach (var label in labels)
            conn.Query($"CREATE CONSTRAINT {Name(label)}_id FOR (n:{Name(label)}) REQUIRE n.id IS UNIQUE");

        foreach (var group in graph.Nodes.GroupBy(n => n.Label))
        {
            var searchable = group.Where(n => n.Props.ContainsKey("embedding")).ToList();
            var plain = group.Where(n => !n.Props.ContainsKey("embedding")).ToList();
            CreateNodes(conn, $"{Name(group.Key)}", plain);
            CreateNodes(conn, $"{Name(group.Key)}:{GraphSet.Searchable}", searchable);
        }

        var labelOf = graph.Nodes.ToDictionary(n => n.Id, n => n.Label, StringComparer.Ordinal);
        foreach (var group in graph.Edges.GroupBy(e => (e.Type, From: labelOf[e.From], To: labelOf[e.To])))
        {
            var rows = group.Select(e => (object)new Dictionary<string, object> { ["from"] = e.From, ["to"] = e.To, ["props"] = e.Props }).ToList();
            foreach (var batch in rows.Chunk(EdgeBatch))
            {
                var created = Scalar(conn,
                    $"UNWIND $rows AS r MATCH (a:{Name(group.Key.From)} {{id: r.from}}) MATCH (b:{Name(group.Key.To)} {{id: r.to}}) " +
                    $"CREATE (a)-[e:{Name(group.Key.Type)}]->(b) SET e = r.props RETURN count(e)", batch);
                if (created != batch.Length)
                    throw new InvalidOperationException($"{group.Key}: created {created} of {batch.Length} relationships");
            }
        }

        conn.Query($"CREATE VECTOR INDEX {VectorIndex} FOR (n:{GraphSet.Searchable}) ON (n.embedding) WITH [n.searchLabel] " +
                   $"OPTIONS {{indexConfig: {{`vector.dimensions`: {graph.Dimensions}, `vector.similarity_function`: 'cosine'}}}}");
        conn.Query($"CREATE FULLTEXT INDEX {FulltextIndex} FOR (n:{GraphSet.Searchable}) ON EACH [n.searchText]");
        db.Checkpoint();

        return new BuildResult(graph.Nodes.Count, graph.Edges.Count,
            graph.Nodes.GroupBy(n => n.Label).ToDictionary(g => g.Key, g => g.Count()),
            graph.Edges.GroupBy(e => e.Type).ToDictionary(g => g.Key, g => g.Count()),
            clock.Elapsed);
    }

    private static void CreateNodes(RelateConnection conn, string labels, List<StoreNode> nodes)
    {
        foreach (var batch in nodes.Chunk(NodeBatch))
        {
            var rows = batch.Select(n => (object)n.Props.ToDictionary(p => p.Key, p => p.Value is float[] v ? CypherVector.FromSingles(v) : p.Value)).ToList();
            var created = Scalar(conn, $"UNWIND $rows AS r CREATE (n:{labels}) SET n = r RETURN count(n)", rows);
            if (created != batch.Length) throw new InvalidOperationException($"{labels}: created {created} of {batch.Length} nodes");
        }
    }

    private static long Scalar(RelateConnection conn, string cypher, IReadOnlyList<object> rows)
    {
        using var tx = conn.BeginTransaction();
        var count = tx.Query(cypher, new Dictionary<string, object?> { ["rows"] = rows }).Scalar<long>();
        tx.Commit();
        return count;
    }

    /// <summary>Labels and types are written into the query text, so they must be plain identifiers.</summary>
    private static string Name(string identifier) =>
        Identifier().IsMatch(identifier) ? identifier : throw new InvalidDataException($"not a plain identifier: {identifier}");

    [GeneratedRegex("^[A-Za-z][A-Za-z_]*$")]
    private static partial Regex Identifier();
}
