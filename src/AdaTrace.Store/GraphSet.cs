using System.Text.Json;
using AdaTrace.Search;

namespace AdaTrace.Store;

/// <summary>A node to load: id, label, the layer it comes from and its properties (Cypher-storable values).</summary>
public sealed record StoreNode(string Id, string Label, string Layer, Dictionary<string, object> Props);

/// <summary>A relationship to load.</summary>
public sealed record StoreEdge(string Type, string From, string To, Dictionary<string, object> Props);

/// <summary>
/// Everything a project's generated/ folder holds, joined into one node and edge set: the code graph (graph-v1),
/// the trace graph (trace-v1), the synthetic process layer (process-v1), AI summaries (summaries-v1) as properties
/// of code nodes, and embeddings (embeddings-v1) as properties of the nodes they describe.
/// </summary>
public sealed class GraphSet
{
    public const string Searchable = "Searchable";
    public const string BrokenTrace = "BrokenTrace";
    public const string HasBrokenTrace = "HAS_BROKEN_TRACE";

    public required IReadOnlyList<StoreNode> Nodes { get; init; }
    public required IReadOnlyList<StoreEdge> Edges { get; init; }
    public required string EmbeddingModel { get; init; }
    public required int Dimensions { get; init; }

    public static GraphSet Load(string generatedDir)
    {
        string In(string file) => Path.Combine(generatedDir, file);
        var nodes = new Dictionary<string, StoreNode>(StringComparer.Ordinal);
        var edges = new List<StoreEdge>();
        foreach (var (file, layer) in new[] { ("code.graph.json", "code"), ("trace.json", "trace"), ("process.json", "process") })
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(In(file)));
            foreach (var n in json.RootElement.GetProperty("nodes").EnumerateArray())
            {
                var id = n.GetProperty("id").GetString()!;
                var props = Props(n.GetProperty("props"));
                props["id"] = id;
                props["layer"] = layer;
                if (!nodes.TryAdd(id, new StoreNode(id, n.GetProperty("label").GetString()!, layer, props)))
                    throw new InvalidDataException($"{file}: node id {id} is also in another layer");
            }
            foreach (var e in json.RootElement.GetProperty("edges").EnumerateArray())
                edges.Add(new StoreEdge(e.GetProperty("type").GetString()!, e.GetProperty("from").GetString()!, e.GetProperty("to").GetString()!,
                    e.TryGetProperty("props", out var p) ? Props(p) : []));

            // Broken trace links (trace-v1 diagnostics) become nodes, so queries can find them next to what they break.
            if (layer == "trace")
            {
                var number = 0;
                foreach (var b in json.RootElement.GetProperty("diagnostics").GetProperty("brokenTraces").EnumerateArray())
                {
                    var id = $"broken:{++number:D3}";
                    var props = Props(b);
                    props.Remove("from");
                    props["id"] = id;
                    props["layer"] = layer;
                    nodes.Add(id, new StoreNode(id, BrokenTrace, layer, props));
                    edges.Add(new StoreEdge(HasBrokenTrace, b.GetProperty("from").GetString()!, id, []));
                }
            }
        }

        // AI summaries: searchable descriptions on code nodes, kept apart from the source comment (doc).
        using (var summaries = JsonDocument.Parse(File.ReadAllBytes(In("summaries.json"))))
        {
            foreach (var s in summaries.RootElement.GetProperty("summaries").EnumerateArray())
            {
                var node = nodes[s.GetProperty("id").GetString()!];
                node.Props["aiSummary"] = s.GetProperty("summary").GetString()!;
                node.Props["aiModel"] = s.GetProperty("model").GetString()!;
            }
        }

        // Embeddings: the vector and the kind of node, for the one vector index over all searchable nodes.
        var embeddings = EmbeddingStore.Read(In("embeddings.json"));
        var texts = EmbeddingTexts.Build(In("code.graph.json"), In("trace.json"), In("summaries.json"), In("process.json"))
            .ToDictionary(t => t.Id, t => t.Text, StringComparer.Ordinal);
        foreach (var e in embeddings.Items)
        {
            var node = nodes[e.Id];
            node.Props["embedding"] = e.Vector;
            node.Props["searchLabel"] = node.Label;
            node.Props["searchText"] = texts[e.Id];
        }

        var missing = edges.SelectMany(e => new[] { e.From, e.To }).Where(id => !nodes.ContainsKey(id)).Distinct().Take(5).ToList();
        if (missing.Count > 0) throw new InvalidDataException($"edges end at unknown nodes, e.g. {string.Join(", ", missing)}");

        return new GraphSet
        {
            Nodes = nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).ToList(),
            Edges = edges,
            EmbeddingModel = embeddings.Model,
            Dimensions = embeddings.Dimensions,
        };
    }

    private static Dictionary<string, object> Props(JsonElement props) =>
        props.EnumerateObject().ToDictionary(p => p.Name, p => Value(p.Value), StringComparer.Ordinal);

    private static object Value(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString()!,
        JsonValueKind.Number => v.GetInt64(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array when v.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Number) => v.EnumerateArray().Select(x => x.GetInt64()).ToArray(),
        JsonValueKind.Array => v.EnumerateArray().Select(x => x.GetString()!).ToArray(),
        _ => throw new InvalidDataException($"property value {v} can't be stored"),
    };
}
